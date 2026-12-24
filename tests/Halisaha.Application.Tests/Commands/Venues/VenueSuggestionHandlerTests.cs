using Halisaha.Application.Commands.Venues;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Tests.Commands.Venues;

/// <summary>Dilim 36c: oyuncu önerir, yönetici kapatır. Onay <see cref="VenueHandlerTests"/>'te: sahayı eklemek onaydır.</summary>
public class VenueSuggestionHandlerTests
{
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Admin = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeLocationQueries _locations;
    private readonly FakePlayerProfileRepository _profiles;
    private readonly FakeVenueSuggestionStore _suggestions = new();
    private readonly FakeAdminActionLog _actions;
    private readonly PlayerProfile _mert = new(Mert, Position.Forward, 34023);

    public VenueSuggestionHandlerTests()
    {
        var log = new CallLog();
        _unitOfWork = new FakeUnitOfWork(log);
        _locations = new FakeLocationQueries(log, _unitOfWork);
        _profiles = new FakePlayerProfileRepository(log, _unitOfWork);
        _actions = new FakeAdminActionLog(_unitOfWork);
        _profiles.Stored[Mert] = _mert;
    }

    private Task<Guid> Suggest(string? name = "Arena") =>
        new SuggestVenueHandler(_locations, _profiles, _suggestions, _unitOfWork, new FixedTimeProvider(Now))
            .HandleAsync(new SuggestVenueCommand(Mert, name, 34001, "Moda'da, köprünün altı"), CancellationToken.None);

    private async Task<string> CodeOf(Func<Task> act) => (await Assert.ThrowsAsync<DomainException>(act)).Code;

    [Fact]
    public async Task Suggest_IsStoredAsPending()
    {
        var id = await Suggest();

        var stored = Assert.Single(_suggestions.Stored);
        Assert.Equal((id, Mert, VenueSuggestionStatus.Pending, Now), (stored.Id, stored.SuggestedById, stored.Status, stored.CreatedAt));
    }

    [Fact]
    public async Task Suggest_RefusalsHaveTheirOwnCodes_AndStoreNothing()
    {
        Assert.Equal("venue_suggestion.invalid_name", await CodeOf(() => Suggest(" ")));

        _locations.DistrictExists = false;
        Assert.Equal("venue.district_not_found", await CodeOf(() => Suggest()));
        _locations.DistrictExists = true;

        _suggestions.Listed = true;
        Assert.Equal("venue_suggestion.already_listed", await CodeOf(() => Suggest()));
        Assert.Empty(_suggestions.Stored);
    }

    [Fact]
    public async Task Suggest_TheSameTwice_AndTheSixthPending_Are409()
    {
        await Suggest("Bir");
        Assert.Equal("venue_suggestion.already_suggested", await CodeOf(() => Suggest("Bir")));
        foreach (var name in new[] { "İki", "Üç", "Dört", "Beş" })
        {
            await Suggest(name);
        }

        Assert.Equal("venue_suggestion.too_many", await CodeOf(() => Suggest("Altı")));
        _suggestions.Stored[0].Decline(VenueSuggestionStatus.NotVerified, Now);
        await Suggest("Altı"); // karar verilince yer açılır
    }

    [Fact]
    public async Task Suggest_WithoutAnActiveProfile_Is403()
    {
        SuspensionPolicy.Suspend(_mert, Admin, "x", [], Now);
        Assert.Equal("profile.required", await CodeOf(() => Suggest()));

        _profiles.Stored.Clear(); // yönetici: profili yok
        Assert.Equal("profile.required", await CodeOf(() => Suggest()));
    }

    [Fact]
    public async Task Decline_StoresTheReason_AndIsRecorded()
    {
        var id = await Suggest();

        await Decline(id);

        Assert.Equal(VenueSuggestionStatus.AlreadyListed, _suggestions.Stored[0].Status);
        Assert.Equal((AdminActionType.SuggestionDeclined, "Arena"), (_actions.Added.Single().Type, _actions.Added.Single().Detail));
        Assert.Equal("venue_suggestion.already_decided", await CodeOf(() => Decline(id)));
        Assert.Equal("venue_suggestion.not_found", await CodeOf(() => Decline(Guid.NewGuid())));
        Assert.Single(_actions.Added);
    }

    [Fact]
    public async Task CleanUp_KeepsSuggestionsHalfAYear_AndTheLogAYear()
    {
        var deleted = await new CleanUpAdminDataHandler(_suggestions, _actions, new FixedTimeProvider(Now)).HandleAsync(CancellationToken.None);

        Assert.Equal((3, Now.AddDays(-180), Now.AddDays(-365)), (deleted, _suggestions.DeletedBefore, _actions.DeletedBefore));
    }

    private Task Decline(Guid id) => new DeclineVenueSuggestionHandler(_suggestions, _actions, _unitOfWork, new FixedTimeProvider(Now))
        .HandleAsync(new DeclineVenueSuggestionCommand(Admin, id, VenueSuggestionStatus.AlreadyListed), CancellationToken.None);
}

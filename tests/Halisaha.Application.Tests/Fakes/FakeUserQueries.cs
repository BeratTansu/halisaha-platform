using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Players;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeUserQueries : IUserQueries
{
    public MeResult? Result { get; set; }

    public Guid? ReceivedUserId { get; private set; }

    public Task<MeResult?> GetMeAsync(Guid userId, CancellationToken cancellationToken)
    {
        ReceivedUserId = userId;
        return Task.FromResult(Result);
    }

    /// <summary>Maç açma gibi profil isteyen işlemler için; varsayılan: oyuncu.</summary>
    public bool HasPlayerProfile { get; set; } = true;

    /// <summary>Parti 2: askıdaki kullanıcılar. <see cref="Log"/> verilirse sorgu sıra log'una yazılır.</summary>
    public HashSet<Guid> Suspended { get; } = [];

    public CallLog? Log { get; set; }

    public Task<bool> IsSuspendedAsync(Guid userId, CancellationToken cancellationToken)
    {
        Log?.Record("users.is_suspended");
        return Task.FromResult(Suspended.Contains(userId));
    }

    public Task<bool> HasPlayerProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        ReceivedUserId = userId;
        return Task.FromResult(HasPlayerProfile);
    }

    /// <summary>Dilim 37: pozisyonunu henüz seçmemiş oyuncu.</summary>
    public bool NeedsPosition { get; set; }

    public Task<bool> NeedsPositionAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(NeedsPosition);

    /// <summary>Maç aramasının varsayılan bölgesi; <c>null</c> = profil yok.</summary>
    public int? PreferredDistrictId { get; set; }

    public Task<int?> GetPreferredDistrictIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        ReceivedUserId = userId;
        return Task.FromResult(PreferredDistrictId);
    }

    /// <summary>Profil soruları (Dilim 22); <c>null</c> = profil yok.</summary>
    public Halisaha.Application.Queries.Me.AssessmentSnapshot? Assessment { get; set; }

    public Task<Halisaha.Application.Queries.Me.AssessmentSnapshot?> GetAssessmentAsync(Guid userId, CancellationToken cancellationToken)
    {
        ReceivedUserId = userId;
        return Task.FromResult(Assessment);
    }

    /// <summary>Koda göre oyuncular (Dilim 10); sözlükte yoksa <c>null</c>.</summary>
    public Dictionary<string, PlayerLookupResult> PlayersByCode { get; } = [];

    public string? ReceivedCode { get; private set; }

    public Task<PlayerLookupResult?> FindPlayerByCodeAsync(string code, CancellationToken cancellationToken)
    {
        ReceivedCode = code;
        return Task.FromResult(PlayersByCode.GetValueOrDefault(code));
    }
}

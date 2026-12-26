using Halisaha.Domain.Entities;
using Halisaha.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence;

public class HalisahaDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public HalisahaDbContext(DbContextOptions<HalisahaDbContext> options) : base(options)
    {
        
    }

    public DbSet<Match> Matches => Set<Match>();
    public DbSet<MatchRequest> MatchRequests => Set<MatchRequest>();
    public DbSet<MatchGuest> MatchGuests => Set<MatchGuest>();
    public DbSet<Rating> Ratings => Set<Rating>();
    public DbSet<Venue> Venues => Set<Venue>();
    public DbSet<VenueSuggestion> VenueSuggestions => Set<VenueSuggestion>();
    public DbSet<AdminAction> AdminActions => Set<AdminAction>();
    public DbSet<PlayerProfile> PlayerProfiles => Set<PlayerProfile>();
    public DbSet<Province> Provinces => Set<Province>();
    public DbSet<District> Districts => Set<District>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<MvpVote> MvpVotes => Set<MvpVote>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<FriendRequest> FriendRequests => Set<FriendRequest>();
    public DbSet<FriendLink> FriendLinks => Set<FriendLink>();
    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<Suspension> Suspensions => Set<Suspension>();
    public DbSet<PlayerAvailability> PlayerAvailabilities => Set<PlayerAvailability>();

    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<MatchChatRead> MatchChatReads => Set<MatchChatRead>();

    public DbSet<ChatDelivery> ChatDeliveries => Set<ChatDelivery>();

    internal DbSet<Halisaha.Infrastructure.Authentication.RefreshTokens.PhoneDevice> PhoneDevices =>
        Set<Halisaha.Infrastructure.Authentication.RefreshTokens.PhoneDevice>();

    // Karar 42: kalıcı takım.
    public DbSet<Squad> Squads => Set<Squad>();
    public DbSet<SquadLink> SquadLinks => Set<SquadLink>();
    public DbSet<SquadInvitation> SquadInvitations => Set<SquadInvitation>();
    public DbSet<SquadApplication> SquadApplications => Set<SquadApplication>();
    public DbSet<SquadAnswer> SquadAnswers => Set<SquadAnswer>();
    public DbSet<SquadReport> SquadReports => Set<SquadReport>();
    public DbSet<SquadAd> SquadAds => Set<SquadAd>();
    public DbSet<SquadOffer> SquadOffers => Set<SquadOffer>();
    public DbSet<MatchPairing> MatchPairings => Set<MatchPairing>();

    /// <summary>
    /// "Etkin profil" (Dilim 26 Parti 2): silinmemiş ve askıda değil (<see cref="PlayerProfile.IsActive"/>'in SQL'i). Profil gerektiren
    /// her soru, listeler ve arama bunu kullanır; tanım tek yerde, yeni bir durum eklenirse tek satır değişir. Sorgunun içinde
    /// kullanılınca EF bu ifadeyi sorguya gömer (ayrı komut değil).
    /// </summary>
    public IQueryable<PlayerProfile> ActivePlayerProfiles => PlayerProfiles.Where(p => p.DeletedAt == null && p.SuspendedAt == null);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(typeof(HalisahaDbContext).Assembly);

        // PostgreSQL'in kendi işlevi: şema değişikliği değil.
        builder.HasDbFunction(typeof(SearchText).GetMethod(nameof(SearchText.Translate))!).HasName("translate").IsBuiltIn();
    }

    /// <summary>
    /// Dilim 21: maçların (Dilim 26'dan beri her <see cref="INotificationSource"/>'un: arkadaşlık isteği, arkadaşlık) bu değişiklikte
    /// doğurduğu bildirimler aynı SaveChanges'ta satır olur. Olay ve bildirimi ya birlikte
    /// yazılır ya hiç (UnitOfWork'ün transaction'ı); handler'ların bildirim yazmayı hatırlaması gerekmez.
    /// </summary>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        AddRaisedNotifications();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AddRaisedNotifications();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    private void AddRaisedNotifications()
    {
        // ToList: Notifications.AddRange takip listesini değiştirir; listeyi gezerken değiştirmemek için önce kopya.
        var raised = ChangeTracker.Entries<INotificationSource>().SelectMany(entry => entry.Entity.TakeNotifications()).ToList();
        Notifications.AddRange(raised);
        _notified.UnionWith(raised.Select(n => n.RecipientUserId));
    }

    private readonly HashSet<Guid> _notified = [];

    /// <summary>Son çağrıdan beri bildirim yazılan kişiler; liste boşalır. Telefonlarına sinyal kayıttan sonra gider.</summary>
    internal IReadOnlyCollection<Guid> TakeNotified()
    {
        Guid[] people = [.. _notified];
        _notified.Clear();
        return people;
    }
}
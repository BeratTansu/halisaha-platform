using System.Text;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.GetMe;

/// <summary>
/// <c>GET /api/me</c>'nin verisi (L7). Bir okuma modeli: domain entity'si değil, sorgunun doğrudan ürettiği DTO
/// (Karar 6). <see cref="Profile"/> null ise kullanıcının oyuncu profili yoktur (ör. Admin, Karar 2 bileşimi).
/// <see cref="IsAdmin"/> veritabanındaki güncel rolden gelir, token'dan değil: istemci (Blazor) admin menüsünü
/// göstermek için JWT'yi çözmez (Dilim 6).
/// </summary>
public sealed record MeResult(
    Guid UserId,
    string Email,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    bool ShowPhoneOnRoster,
    bool IsAdmin,
    PlayerProfileSummary? Profile)
{
    /// <summary>Dilim 37: yalnızca Google'la girenin parolası yok; parola değiştirme ve hesap silme ekranı buna bakar.</summary>
    public bool HasPassword { get; init; } = true;

    // Kişisel veri ToString'de görünmez (log'a kişisel veri yazılmaz).
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"UserId = {UserId}, IsAdmin = {IsAdmin}, HasProfile = {Profile is not null}");
        return true;
    }
}

/// <summary>
/// <c>PlayerCode</c>: kendi oyuncu kodun (Dilim 10), saklanan biçimde; yalnızca sana gösterilir, sen paylaşırsın.
/// <c>Stats</c>: kendi puan ve güvenilirlik özetin (Dilim 9); sorgudan boş gelir, handler doldurur.
/// <c>Side</c>, <c>SecondaryPosition</c>, <c>Answers</c> (Dilim 22): profil soruları, ham; <c>Assessment</c> onlardan hesaplanır,
/// sorgudan boş gelir, handler doldurur (sonuç ekranıyla aynı fonksiyon).
/// </summary>
public sealed record PlayerProfileSummary(
    Position PreferredPosition,
    int SkillLevel,
    LocationSummary District,
    LocationSummary Province,
    string PlayerCode,
    PlayerStatsSummary? Stats,
    PlayingSide Side,
    Position? SecondaryPosition,
    IReadOnlyList<AssessmentAnswerRow> Answers,
    ProfileAssessment? Assessment)
{
    /// <summary>Dilim 22: geldiği tamamlanmış maç sayısı, MVP sayısı ve kadroda gösterme tercihi.</summary>
    public MatchRecordSummary MatchRecord { get; init; } = new(false, 0, 0);

    /// <summary>Dilim 37: pozisyon henüz seçilmedi; <see cref="PreferredPosition"/> yer tutucu.</summary>
    public bool NeedsPosition { get; init; }

    /// <summary>Dilim 26: profilim arkadaşlarıma görünsün mü.</summary>
    public bool ShowProfileToFriends { get; init; } = true;

    /// <summary>Dilim 33: sohbette "görüldü" bilgisi.</summary>
    public bool ReadReceipts { get; init; } = true;

    /// <summary>Dilim 29: forma rengi ve numarası; seçilmediyse <c>null</c> (baş harfler görünür).</summary>
    public JerseySummary? Jersey { get; init; }
}

/// <summary>
/// "12 maç · 3 kez MVP" (Dilim 22, N22-8): "geldi" işaretlendiği tamamlanmış maçlar ve maçın oyuncusu seçildiği maçlar.
/// Hesaplanır, saklanmaz.
/// </summary>
public sealed record MatchRecordSummary(bool ShowOnRoster, int Matches, int Mvps);

/// <summary>Bir profil sorusunun ham cevabı (Dilim 22), sorgudan.</summary>
public sealed record AssessmentAnswerRow(AssessmentQuestion Question, int Answer);

/// <summary>
/// Profil sayfasının gördüğü (Dilim 22): "Profilini tamamla" gerekiyor mu ve özellikler (bekliyorsa geçici: hepsi seviye).
/// </summary>
public sealed record ProfileAssessment(bool IsPending, IReadOnlyList<AttributeScore> Attributes);

public sealed record LocationSummary(int Id, string Name);

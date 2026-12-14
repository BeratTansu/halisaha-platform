namespace Halisaha.Domain.Entities;

/// <summary>
/// Bir askı kaydı (Dilim 26 Parti 2): kim, ne zaman, hangi iç notla, hangi bildirimlere dayanarak askıya aldı; kim, ne zaman kaldırdı.
/// Kişinin anlık durumu <see cref="PlayerProfile.SuspendedAt"/>'te (her sorgu onu okur); bu satır geçmiş ve KVKK işlem kaydı. Kişiye
/// gösterilmez (D4: yalnızca "askıda" ve itiraz adresi); iç notu yalnızca admin görür. Bir kişinin en çok bir açık (kaldırılmamış)
/// kaydı olur: eşzamanlı ikinci askı 23505 → <c>suspension.already_active</c>.
/// </summary>
public class Suspension
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }

    /// <summary>Askıya alan admin.</summary>
    public Guid? SuspendedById { get; private set; }

    public DateTimeOffset SuspendedAt { get; private set; }

    /// <summary>Zorunlu iç not (en fazla <see cref="Rules.SuspensionPolicy.MaxNoteLength"/>): neden askıya alındığı, admin için.</summary>
    public string Note { get; private set; } = string.Empty;

    /// <summary>
    /// Dayanak bildirimler: askı anında kişi hakkındaki açık bildirimler (hepsi aynı anda incelendi olur). Saklama temizliği bu
    /// bildirimleri askı kaydı yaşadıkça silmez.
    /// </summary>
    public Guid[] ReportIds { get; private set; } = [];

    public DateTimeOffset? LiftedAt { get; private set; }
    public Guid? LiftedById { get; private set; }

    public bool IsActive => LiftedAt is null;

    private Suspension() { } // EF Core

    internal Suspension(Guid userId, Guid adminId, string note, Guid[] reportIds, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        SuspendedById = adminId;
        Note = note;
        ReportIds = reportIds;
        SuspendedAt = now;
    }

    internal void MarkLifted(Guid adminId, DateTimeOffset now) => (LiftedAt, LiftedById) = (now, adminId);
}

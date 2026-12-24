using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

public class PlayerProfile
{
    public Guid UserId { get; private set; }
    public Position PreferredPosition { get; private set; }

    /// <summary>
    /// Pozisyonunu kendisi seçti mi (Dilim 37). Kısa kayıtta sorulmaz: ilk başvuruda, davet kabulünde ya da maç açarken sorulur. O ana
    /// kadar <see cref="PreferredPosition"/> yer tutucudur (orta saha) ve kişi hiçbir kadroya giremez.
    /// </summary>
    public bool PositionChosen { get; private set; } = true;

    /// <summary>
    /// Seviye (1–5). Dilim 22'den beri oyuncu seçmez: profil sorularının cevaplarından hesaplanır ve yalnızca
    /// <see cref="Recalculate"/> yazar ("hesaplayan kapı yazmaz, yazan kapı tek olur"). Kolon olarak durur çünkü arama,
    /// öneri ve dengeleme onu SQL'de okur. Sorular cevaplanana kadar geçici: yeni profilde
    /// <see cref="MatchRules.ProvisionalSkillLevel"/>, eski profilde oyuncunun eskiden seçtiği.
    /// </summary>
    public int SkillLevel { get; private set; }
    public int PreferredDistrictId { get; private set; }

    /// <summary>Birinci hattaki taraf (Dilim 22, N22-2). Kalecide hep <see cref="PlayingSide.Any"/>.</summary>
    public PlayingSide Side { get; private set; }

    /// <summary>İsteğe bağlı ikinci hat (N22-2); birinciyle aynı olamaz.</summary>
    public Position? SecondaryPosition { get; private set; }

    /// <summary>
    /// Kadroda "12 maç · 3 kez MVP" görünsün mü (Dilim 22, N22-8). Kişinin tercihi, varsayılan kapalı: sayılar ona ait ve
    /// herkesin önüne çıkmayı kendisi seçer.
    /// </summary>
    public bool ShowMatchRecord { get; private set; }

    /// <summary>
    /// Arkadaşlarım profilimi görsün mü (Dilim 26, A6). Varsayılan açık: arkadaşlık karşılıklı onay ve görünen yalnızca arkadaşlara
    /// (hukukçuya soru). Kapalıyken arkadaş yalnızca adını ve "Bu profil gizli" görür (B5).
    /// </summary>
    public bool ShowProfileToFriends { get; private set; } = true;

    /// <summary>
    /// "Görüldü" bilgisi (Dilim 33). Varsayılan açık ve karşılıklı: kapatan kimseye gördüğünü söylemez, kimseninkini de görmez.
    /// </summary>
    public bool ReadReceipts { get; private set; } = true;

    /// <summary>
    /// Yeniden açıldığı an: ondan önce gönderilen mesajlarda "görüldü" hiç çıkmaz. Yoksa kapalıyken okuduğu, ayarı açınca geriye dönük
    /// belli olurdu. Hiç kapatmayanda boş.
    /// </summary>
    public DateTimeOffset? ReadReceiptsSince { get; private set; }

    /// <summary>
    /// Avatarın forma rengi ve numarası (Dilim 29); ikisi birlikte dolu ya da boş (<see cref="Jersey"/>). Boşsa adının baş harfleri
    /// görünür. Ayrı kolonlar: okuma sorguları onları doğrudan projekte eder.
    /// </summary>
    public JerseyColor? JerseyColor { get; private set; }

    public int? JerseyNumber { get; private set; }

    /// <summary>Profil sorularının son cevaplandığı an; <c>null</c> = hiç cevaplanmadı.</summary>
    public DateTimeOffset? AssessedAt { get; private set; }

    private readonly List<AssessmentAnswer> _assessmentAnswers = [];

    /// <summary>Ham cevaplar (N22-5). Özellikler ve seviye bunlardan hesaplanır, saklanmaz.</summary>
    public IReadOnlyList<AssessmentAnswer> AssessmentAnswers => _assessmentAnswers;

    /// <summary>
    /// "Profilini tamamla" (N22-5): bugünkü hatlar için gereken bir cevap eksik. Hiç cevaplamayan, ya da sonradan kaleye
    /// geçip kalecilik sorusunu henüz cevaplamayan. Hesaplanır, saklanmaz.
    /// </summary>
    public bool IsAssessmentPending => !PlayerAssessment.IsComplete(Answers(), PreferredPosition, SecondaryPosition);

    /// <summary>Seviyenin hesabı (sonuç ekranı); cevaplar eksikse <c>null</c>.</summary>
    public AssessmentOutcome? Assessment =>
        IsAssessmentPending ? null : PlayerAssessment.Evaluate(Answers(), PreferredPosition, SecondaryPosition);

    /// <summary>
    /// Oyuncu kodu (Dilim 10): saklanan biçim, 8 karakter, öneksiz. Değişmez (yenileme v2). Hesap silinince <c>null</c>
    /// (Dilim 17): kimse silinmiş oyuncuyu kodla bulamaz, davet edemez.
    /// </summary>
    public string? Code { get; private set; }

    /// <summary>
    /// Hesap silindiği (anonimleştirildiği) an (Dilim 17, K6). Profil satırı kalır: maç geçmişi ona bağlı (Restrict).
    /// Aynı zamanda KVKK yönetmeliğinin istediği işlem kaydı.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    public bool IsDeleted => DeletedAt is not null;

    /// <summary>
    /// Askıya alındığı an (Dilim 26 Parti 2, D1); <c>null</c> = askıda değil. Süresiz: yalnızca admin kaldırır. Yazan tek yer
    /// <see cref="SuspensionPolicy"/>; geçmiş (kim, neden, ne zaman kaldırıldı) <see cref="Suspension"/> satırlarında.
    /// </summary>
    public DateTimeOffset? SuspendedAt { get; private set; }

    public bool IsSuspended => SuspendedAt is not null;

    /// <summary>
    /// "Etkin profil" (Parti 2): silinmemiş ve askıda değil. Profil gerektiren her işlem, listeler ve arama bunu sorar; SQL'deki
    /// karşılığı Infrastructure'daki <c>ActivePlayerProfiles</c>.
    /// </summary>
    public bool IsActive => !IsDeleted && !IsSuspended;
    public District? PreferredDistrict { get; private set; }

    private PlayerProfile() { } // EF Core

    /// <summary>
    /// Kayıt. Seviye sorulmaz (Dilim 22): profil soruları cevaplanana kadar <see cref="MatchRules.ProvisionalSkillLevel"/>.
    /// </summary>
    /// <param name="code">Verilmezse rastgele üretilir. Testler ve kodu bilerek seçmek isteyen akışlar için parametre.</param>
    public PlayerProfile(Guid userId, Position position, int districtId, string? code = null)
    {
        if (userId == Guid.Empty)
        {
            throw DomainException.Validation("profile.user_required", "User Id is required.");
        }
        UserId = userId;

        code ??= PlayerCodes.New();
        if (!PlayerCodes.IsValid(code))
        {
            throw new ArgumentException("Player code must come from PlayerCodes.", nameof(code));
        }

        Code = code;
        SkillLevel = MatchRules.ProvisionalSkillLevel;

        Update(position, PlayingSide.Any, null, districtId);
    }

    /// <summary>Kısa kayıt (Dilim 37): pozisyonsuz. Seçilene kadar kadroya giremez.</summary>
    public static PlayerProfile WithoutPosition(Guid userId, int districtId) =>
        new(userId, Position.Midfielder, districtId) { PositionChosen = false };

    /// <summary>İlk başvuruda sorulan pozisyon (Dilim 37). Daha önce seçilmişse yalnızca hattı değiştirir; taraf ve ikinci hat korunur.</summary>
    public void ChoosePosition(Position position)
    {
        var second = SecondaryPosition == position ? null : SecondaryPosition;
        Update(position, Side, second, PreferredDistrictId);
    }

    /// <summary>
    /// Profil soruları (Dilim 22, N22-5): hat, taraf, ikinci hat ve cevapların tamamı birlikte gelir. Önce hepsi doğrulanır,
    /// sonra yazılır: yarısı kaydedilmiş bir cevap seti kalmaz. Tekrar cevaplanabilir; her seferinde seviye yeniden hesaplanır.
    /// </summary>
    public void SubmitAssessment(
        Position primary, PlayingSide side, Position? secondary, IReadOnlyDictionary<AssessmentQuestion, int> answers, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(answers);
        EnsureActive();
        EnsureValidLines(primary, side, secondary);
        PlayerAssessment.EnsureValid(answers, primary, secondary);

        SetLines(primary, side, secondary);

        // Yerinde güncellenir, silinip yeniden eklenmez: aynı anahtarlı (UserId, Question) satır bir SaveChanges içinde hem
        // silinip hem eklenemez. Artık sorulmayan bir cevap (kaleden çıkan birinin kalecilik cevabı) burada zaten olamaz:
        // EnsureValid gönderilen setin tam gereken set olduğunu söyledi; eskiden kalan fazla cevap silinir.
        _assessmentAnswers.RemoveAll(a => !answers.ContainsKey(a.Question));
        foreach (var (question, answer) in answers)
        {
            if (_assessmentAnswers.Find(a => a.Question == question) is { } existing)
            {
                existing.Change(answer);
            }
            else
            {
                _assessmentAnswers.Add(new AssessmentAnswer(question, answer));
            }
        }

        AssessedAt = now;
        Recalculate();
    }

    /// <summary>
    /// Profil düzenleme (Dilim 17; Dilim 22'den beri seviyesiz): hatlar ve ilçe. Birinci hat değişince ağırlıklar değişir,
    /// seviye aynı cevaplardan yeniden hesaplanır; yeni hat için bir cevap eksikse (kaleye geçen ve kalecilik sorusunu
    /// hiç cevaplamamış) seviye olduğu gibi kalır ve profil yeniden "bekliyor" olur.
    /// </summary>
    public void Update(Position primary, PlayingSide side, Position? secondary, int districtId)
    {
        EnsureActive();
        EnsureValidLines(primary, side, secondary);

        SetLines(primary, side, secondary);
        PreferredDistrictId = districtId;
        Recalculate();
    }

    /// <summary>Profilimi arkadaşlarıma göster / gizle (Dilim 26).</summary>
    public void SetProfileVisibility(bool showToFriends)
    {
        EnsureActive();
        ShowProfileToFriends = showToFriends;
    }

    /// <summary>"Görüldü" bilgisini aç / kapat (Dilim 33). Zaten açıkken yeniden açmak başlangıcı ileri almaz.</summary>
    public void SetReadReceipts(bool on, DateTimeOffset now)
    {
        EnsureActive();
        if (on && !ReadReceipts)
        {
            ReadReceiptsSince = now;
        }

        ReadReceipts = on;
    }

    /// <summary>Formanı seç ya da kaldır (Dilim 29); <c>null</c> = baş harflere dön.</summary>
    public void WearJersey(Jersey? jersey)
    {
        EnsureActive();
        (JerseyColor, JerseyNumber) = (jersey?.Color, jersey?.Number);
    }

    /// <summary>Kadroda maç ve MVP sayısını göster / gizle (Dilim 22).</summary>
    public void SetMatchRecordVisibility(bool show)
    {
        EnsureActive();
        ShowMatchRecord = show;
    }

    /// <summary>
    /// Hesap silindi (Dilim 17, K6): kod düşer, an kaydedilir. Pozisyon, seviye ve ilçe kalır (FK; kimseye gösterilmez).
    /// Bir kez olur: ikinci çağrı 409.
    /// </summary>
    public void MarkDeleted(DateTimeOffset now)
    {
        EnsureNotDeleted();
        Code = null;
        DeletedAt = now;

        // Profil soruları kişinin beyanı (Dilim 22 veri envanteri): hesapla birlikte gider.
        _assessmentAnswers.Clear();
        AssessedAt = null;
        ShowMatchRecord = false;

        // Forma kişinin seçimi (Dilim 29): "Silinmiş oyuncu" baş harfsiz ve formasız görünür.
        (JerseyColor, JerseyNumber) = (null, null);
    }

    /// <summary>Askıya alındı (Parti 2). Kuralları <see cref="SuspensionPolicy.Suspend"/> kontrol eder.</summary>
    internal void MarkSuspended(DateTimeOffset now) => SuspendedAt = now;

    /// <summary>Askı kalktı (D7): profil olduğu gibi geri gelir; askı sırasında hiçbir alanı silinmedi.</summary>
    internal void ClearSuspension() => SuspendedAt = null;

    /// <summary>Seviyeyi yazan tek yer: cevaplar bugünkü hatlar için tamamsa hesaplanır, değilse geçici seviye kalır.</summary>
    private void Recalculate()
    {
        if (Assessment is { } outcome)
        {
            SkillLevel = outcome.Level;
        }
    }

    private static void EnsureValidLines(Position primary, PlayingSide side, Position? secondary)
    {
        if (!Enum.IsDefined(primary))
        {
            throw DomainException.Validation("profile.invalid_position", "Position must be one of the defined values.");
        }

        if (!Enum.IsDefined(side))
        {
            throw DomainException.Validation("profile.invalid_side", "Side must be one of the defined values.");
        }

        if (secondary is { } second && (!Enum.IsDefined(second) || second == primary))
        {
            throw DomainException.Validation(
                "profile.invalid_secondary_position", "The second line must be a defined position other than the first.");
        }
    }

    // Kalecinin tarafı yok: kale tek. Gelen taraf sessizce "fark etmez" olur (istemci kalecide tarafı göstermez).
    private void SetLines(Position primary, PlayingSide side, Position? secondary)
    {
        PreferredPosition = primary;
        PositionChosen = true;
        Side = primary == Position.Goalkeeper ? PlayingSide.Any : side;
        SecondaryPosition = secondary;
    }

    private Dictionary<AssessmentQuestion, int> Answers() => _assessmentAnswers.ToDictionary(a => a.Question, a => a.Answer);

    private void EnsureNotDeleted()
    {
        if (IsDeleted)
        {
            throw DomainException.Conflict("profile.deleted", "The account has been deleted.");
        }
    }

    // Askıdaki profil değişmez (Parti 2): handler'lar "etkin profil" sorduğu için buraya gelinmez; burası son savunma hattı.
    private void EnsureActive()
    {
        EnsureNotDeleted();
        if (IsSuspended)
        {
            throw DomainException.Conflict("profile.suspended", "The account is suspended.");
        }
    }
}
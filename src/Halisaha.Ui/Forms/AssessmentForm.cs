using System.Globalization;
using Halisaha.Web.Api;

namespace Halisaha.Web.Forms;

// API'deki enum'ların istemci kopyası (Dilim 22): adlar API'dekiyle aynı kalmalı (JSON'da metin).

/// <summary>Birinci hattaki taraf. <c>Any</c> = "fark etmez".</summary>
public enum PlayingSide { Any = 0, Left = 1, Center = 2, Right = 3 }

public enum PlayerAttribute { Pace = 1, Shooting = 2, Passing = 3, Technique = 4, Defending = 5, Goalkeeping = 6 }

public enum AssessmentQuestion { Pace = 1, Shooting = 2, Passing = 3, Technique = 4, Defending = 5, Goalkeeping = 6, Frequency = 7, TeamHistory = 8 }

/// <summary>Bir profil sorusu: üstteki küçük etiket, soru ve seçenekler (üstten sırayla; cevap 1'den başlar).</summary>
public sealed record AssessmentQuestionText(AssessmentQuestion Question, string Label, string Text, IReadOnlyList<string> Options);

/// <summary>
/// Profil soruları (Dilim 22, N22-5): her özellik için somut cevaplı tek soru, iki deneyim sorusu. Metinler yalnızca burada;
/// hangi sorunun sorulacağı ve hesap sunucuda. Seçenek sayısı sunucudakiyle aynı olmalı (takım geçmişi 3, diğerleri 4).
/// </summary>
public static class AssessmentQuestions
{
    public static IReadOnlyList<AssessmentQuestionText> All { get; } =
    [
        new(AssessmentQuestion.Pace, "Hız", "Halısahada koşu yarışında genelde…",
            ["Geride kalırım", "Ortalardayım", "Öndeyim", "En hızlılardanım"]),
        new(AssessmentQuestion.Shooting, "Şut", "Ceza sahası dışından şutların…",
            ["Nadiren çerçeveyi bulur", "Bazen çerçevede", "Sık sık çerçevede", "Gol atarım"]),
        new(AssessmentQuestion.Passing, "Pas", "Baskı altındayken top sana gelince…",
            ["Genelde kaptırırım", "En yakındakine veririm", "Boştaki arkadaşı bulurum", "Savunmayı yaran pası atarım"]),
        new(AssessmentQuestion.Technique, "Top tekniği", "Topla birebirde rakibin karşısında…",
            ["Topu kaybederim", "Topu korurum ama geçemem", "Arada bir geçerim", "Çoğu zaman geçerim"]),
        new(AssessmentQuestion.Defending, "Defans", "Topla üstüne gelen rakibi…",
            ["Genelde geçirtirim", "Bazen durdururum", "Çoğu zaman durdururum", "Durdurur, topu da kazanırım"]),
        new(AssessmentQuestion.Goalkeeping, "Kalecilik", "Kalede birebir kaldığında…",
            ["Genelde gol olur", "Bazen kurtarırım", "Çoğu zaman kurtarırım", "Kalede en iyilerdenim"]),
        new(AssessmentQuestion.Frequency, "Tecrübe", "Ne sıklıkla halısaha oynuyorsun?",
            ["Ayda 1'den az", "Ayda 2–3 kez", "Haftada 1", "Haftada 2 ve daha fazla"]),
        new(AssessmentQuestion.TeamHistory, "Tecrübe", "Bir takımda düzenli oynadın mı?",
            ["Hayır", "Okul ya da üniversite takımında", "Lisanslı oynadım"]),
    ];

    public static AssessmentQuestionText Of(AssessmentQuestion question) => All.First(q => q.Question == question);

    public static IReadOnlyList<(PlayingSide Value, string Name)> Sides { get; } =
    [
        (PlayingSide.Left, "Sol"),
        (PlayingSide.Center, "Orta"),
        (PlayingSide.Right, "Sağ"),
        (PlayingSide.Any, "Fark etmez"),
    ];

    public static string SideName(PlayingSide side) => Sides.First(s => s.Value == side).Name;

    public static string AttributeName(PlayerAttribute attribute) => Of((AssessmentQuestion)(int)attribute).Label;

    /// <summary>"Forvet · sağ"; kalecide ya da "fark etmez"de yalnızca hat.</summary>
    public static string LineText(Position position, PlayingSide side) =>
        position == Position.Goalkeeper || side == PlayingSide.Any
            ? PositionNames.Of(position)
            : $"{PositionNames.Of(position)} · {SideName(side).ToLowerInvariant()}";

    /// <summary>"4,2": Türkçe ondalık virgülü. Sabit kültürle (MatchText'teki km gibi), tarayıcının diline bakılmaz.</summary>
    public static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');
}

/// <summary>
/// Adım adım profil soruları (Dilim 22, N22-V1 B): ekranda tek soru. İlk adım hatlar (birinci hat, taraf, isteğe bağlı ikinci
/// hat), sonra özellik soruları, kaleye dokunan biri için kalecilik, en sonda iki deneyim sorusu: 8 ya da 9 adım. Ara durum
/// yalnızca burada (istemcide); sonda tek istek. Önceki cevaplar varsa dolu gelir ("Soruları yeniden cevapla").
/// </summary>
public sealed class AssessmentForm
{
    private static readonly AssessmentQuestion[] FieldQuestions =
        [AssessmentQuestion.Pace, AssessmentQuestion.Shooting, AssessmentQuestion.Passing, AssessmentQuestion.Technique, AssessmentQuestion.Defending];

    public Position? Position { get; set; }

    public PlayingSide Side { get; set; } = PlayingSide.Any;

    public Position? SecondaryPosition { get; set; }

    public Dictionary<AssessmentQuestion, int> Answers { get; } = [];

    /// <summary>0 = hatlar, 1.. = <see cref="Questions"/>'taki sorular.</summary>
    public int Step { get; private set; }

    public bool AsksGoalkeeping => Position == Forms.Position.Goalkeeper || SecondaryPosition == Forms.Position.Goalkeeper;

    /// <summary>Hatlara göre sorulacaklar; hat değişince listesi de değişir (kaleciliğe geçen kalecilik sorusunu görür).</summary>
    public IReadOnlyList<AssessmentQuestion> Questions =>
        AsksGoalkeeping
            ? [.. FieldQuestions, AssessmentQuestion.Goalkeeping, AssessmentQuestion.Frequency, AssessmentQuestion.TeamHistory]
            : [.. FieldQuestions, AssessmentQuestion.Frequency, AssessmentQuestion.TeamHistory];

    public int StepCount => Questions.Count + 1;

    public bool IsLinesStep => Step == 0;

    public bool IsLastStep => Step == StepCount - 1;

    public AssessmentQuestion? CurrentQuestion => IsLinesStep ? null : Questions[Step - 1];

    /// <summary>Bu adım cevaplandı mı: "İleri" ancak o zaman açılır.</summary>
    public bool CanContinue => IsLinesStep ? Position is not null : Answers.ContainsKey(CurrentQuestion!.Value);

    public static AssessmentForm From(Assessment assessment)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        var form = new AssessmentForm
        {
            Position = assessment.PreferredPosition,
            Side = assessment.Side,
            SecondaryPosition = assessment.SecondaryPosition,
        };
        foreach (var (question, answer) in assessment.Answers ?? [])
        {
            form.Answers[question] = answer;
        }

        return form;
    }

    public void ChoosePosition(Position position)
    {
        Position = position;
        if (SecondaryPosition == position)
        {
            SecondaryPosition = null; // ikinci hat birinciyle aynı olamaz (sunucunun kuralı)
        }

        if (position == Forms.Position.Goalkeeper)
        {
            Side = PlayingSide.Any; // kalenin tarafı yok
        }
    }

    public void Choose(int answer)
    {
        if (CurrentQuestion is { } question)
        {
            Answers[question] = answer;
        }
    }

    public void Next()
    {
        if (CanContinue && !IsLastStep)
        {
            Step++;
        }
    }

    public void Back()
    {
        if (Step > 0)
        {
            Step--;
        }
    }

    /// <summary>
    /// API'ye giden gövde: <c>SubmitAssessmentRequest</c>. Yalnızca bugünkü hatlar için sorulan cevaplar gider: kaleden çıkan
    /// birinin eski kalecilik cevabı gönderilmez (sunucu fazlasını reddeder).
    /// </summary>
    public object ToRequest() => new
    {
        preferredPosition = Position ?? throw new InvalidOperationException("Position is required."),
        side = Side,
        secondaryPosition = SecondaryPosition,
        answers = Questions.ToDictionary(q => q.ToString(), q => Answers.TryGetValue(q, out var a)
            ? a
            : throw new InvalidOperationException($"Question '{q}' has no answer.")),
    };
}

/// <summary>Sonuç ekranının cümleleri (Dilim 22): sayılar sunucudan, yalnızca metne çevrilir.</summary>
public static class AssessmentText
{
    /// <summary>Hangi özelliklerin ağır bastığı, birinci hatta göre.</summary>
    public static string Emphasis(Position position) => position switch
    {
        Position.Goalkeeper => "Kalede kalecilik ağır basar.",
        Position.Defender => "Defansta defans ve hız ağır basar.",
        Position.Midfielder => "Orta sahada pas ve top tekniği ağır basar.",
        _ => "Forvette şut ve hız ağır basar.",
    };

    /// <summary>"Ağırlıklı ortalama 4,2 · düzeltme yok → 4" ya da "… · haftada 2+ oynuyorsun +0,25 · takım geçmişi +0,25 → 5".</summary>
    public static string Summary(AssessmentCalculation calculation, int level)
    {
        ArgumentNullException.ThrowIfNull(calculation);
        var parts = new List<string> { $"Ağırlıklı ortalama {AssessmentQuestions.Number(calculation.WeightedAverage)}" };
        if (calculation.FrequencyAdjustment < 0)
        {
            parts.Add($"ayda 1'den az oynuyorsun −{AssessmentQuestions.Number(-calculation.FrequencyAdjustment)}");
        }
        else if (calculation.FrequencyAdjustment > 0)
        {
            parts.Add($"haftada 2+ oynuyorsun +{AssessmentQuestions.Number(calculation.FrequencyAdjustment)}");
        }

        if (calculation.TeamHistoryAdjustment > 0)
        {
            parts.Add($"takım geçmişi +{AssessmentQuestions.Number(calculation.TeamHistoryAdjustment)}");
        }

        if (calculation.FrequencyAdjustment == 0 && calculation.TeamHistoryAdjustment == 0)
        {
            parts.Add("düzeltme yok");
        }

        return $"{string.Join(" · ", parts)} → {level}";
    }

    /// <summary>"×.25": ağırlık, sonuç ekranındaki gibi.</summary>
    public static string Weight(decimal weight) =>
        "×" + weight.ToString("0.00", CultureInfo.InvariantCulture).TrimStart('0');
}

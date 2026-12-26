using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Matches;
using Halisaha.Api.Contracts.Squads;
using Halisaha.Application.Commands.Matches;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Commands.Ratings;
using Halisaha.Application.Commands.Squads;
using Halisaha.Application.Commands.Stats;
using Halisaha.Application.Queries.Listings;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Queries.Squads;
using Halisaha.Application.Queries.Stats;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Maçlar (Dilim 7). Erişim politikası (Güvenlik ve KVKK dokümanı): bütün endpoint'ler giriş ister (fallback policy,
/// anonim 401); maç açmayı profil kontrolü (handler, 403) sınırlar, rol değil (Karar 2: oyuncu = profil sahibi).
/// </summary>
[ApiController]
[Route("api/matches")]
public sealed class MatchesController : ControllerBase
{
    /// <summary>
    /// Maç açar; organizatör otomatik kadroda. 201 + <c>{ id }</c> + <c>Location</c>. 400 şekil, saha yok ya da domain
    /// kuralı (başlangıç geçmişte / 30 günden ileride, kapasite); 403 profil yok (admin); 409 saha pasif ya da
    /// dışarıdan gelen sayısı kapasiteyi aşıyor.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<MatchCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MatchCreatedResponse>> Create(
        CreateMatchRequest request, [FromServices] CreateMatchHandler handler, CancellationToken cancellationToken)
    {
        var matchId = await handler.HandleAsync(request.ToCommand(User.GetActorId()), cancellationToken);

        // Adres elle yazılmıyor, GetById'nin route'undan üretiliyor: route değişirse Location da onunla değişir.
        return CreatedAtAction(nameof(GetById), new { matchId }, new MatchCreatedResponse(matchId));
    }

    /// <summary>
    /// İlanı çöz (Dilim 19): yapıştırılan metinden Maç aç formunun önerisi. HİÇBİR ŞEY YAZMAZ; maç yine <c>POST /api/matches</c>
    /// ile açılır. Metin modele maskelenmiş gider (telefon, e-posta, ad), saklanmaz ve log'a yazılmaz. 200 öneri; 400 boş ya da
    /// 500 karakterden uzun; 403 profil yok (admin); 429 IP limiti; 503 <c>ai.unavailable</c> (model yok, cevap vermedi ya da
    /// günlük tavan doldu: form elle doldurulur).
    /// </summary>
    [HttpPost("parse-listing")]
    [EnableRateLimiting(ListingParseRateLimiting.PolicyName)]
    [ProducesResponseType<ListingParseResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ListingParseResponse>> ParseListing(
        ParseListingRequest request, [FromServices] ParseListingHandler handler, CancellationToken cancellationToken) =>
        ListingParseResponse.From(await handler.HandleAsync(request.ToQuery(User.GetActorId()), cancellationToken));

    /// <summary>
    /// Katılınabilir maçları arar (açık, başlamamış, boş yeri var). POST, çünkü konum gövdede taşınır, URL'de değil.
    /// Hiçbir şey yazmaz, aynı istek aynı anda aynı cevabı verir. 400 şekil (yarım konum, konum + ilçe birlikte,
    /// sınır dışı yarıçap/sayfa) ya da bölge yok ve profil ilçesi de yok.
    /// </summary>
    [HttpPost("search")]
    [ProducesResponseType<MatchSearchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MatchSearchResponse>> Search(
        SearchMatchesRequest request, [FromServices] SearchMatchesHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request.ToQuery(User.GetActorId()), cancellationToken);
        return MatchSearchResponse.From(result);
    }

    /// <summary>
    /// Kadro; giriş yapmış herkes görür, herkes "Ad S.". İptal edilmiş ya da bitmiş maçınki de. <c>isMe</c> yalnızca isteyenin
    /// satırında doğru (Dilim 13). <c>lineup</c> sahadaki dizilişi (Dilim 15). 404 maç yok.
    /// </summary>
    [HttpGet("{matchId:guid}/roster")]
    [ProducesResponseType<RosterResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RosterResponse>> GetRoster(
        Guid matchId, [FromServices] GetRosterHandler handler, CancellationToken cancellationToken) =>
        RosterResponse.From(await handler.HandleAsync(new GetRosterQuery(matchId, User.GetActorId()), cancellationToken));

    /// <summary>Kadrodaki oyuncu maçtan ayrılır. 204. 404 maç yok; 409 organizatör (iptal etmeli), kadroda değil, maç açık değil ya da başlamış.</summary>
    [HttpPost("{matchId:guid}/leave")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Leave(Guid matchId, [FromServices] LeaveMatchHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new LeaveMatchCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>Organizatör maçı iptal eder. 204. 403 organizatör değil; 404 maç yok; 409 zaten iptal/bitmiş ya da başlamış.</summary>
    [HttpPost("{matchId:guid}/cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(Guid matchId, [FromServices] CancelMatchHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new CancelMatchCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Organizatör maçı tamamlar: başlama anından itibaren, en geç 7 gün içinde. 204. Organizatör kendiliğinden
    /// "geldi" olur. 403 organizatör değil; 404 maç yok; 409 iptal edilmiş ya da zaten tamamlanmış (<c>match.not_open</c>),
    /// henüz başlamamış (<c>match.not_started</c>), 7 gün geçmiş (<c>match.completion_window_closed</c>). Dilim 30: gövde isteğe bağlı,
    /// <c>{ scoreA, scoreB }</c>; gönderilmezse skor sonra girilir.
    /// </summary>
    [HttpPost("{matchId:guid}/complete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Complete(
        Guid matchId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ScoreRequest? request,
        [FromServices] CompleteMatchHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync((request ?? new ScoreRequest(null, null)).ToCompleteCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Skoru gir ya da düzelt (Dilim 30): yalnızca organizatör, tamamlandıktan sonra 14 gün. 204. 400 <c>stats.score_incomplete</c>,
    /// <c>stats.invalid_value</c>; 403; 404; 409 <c>stats.match_not_completed</c>, <c>stats.window_closed</c>, <c>stats.exceeds_score</c>
    /// (onaylanmış gollerin altına inemez; <c>overflows: [{ team, kind, excess }]</c>).
    /// </summary>
    [HttpPut("{matchId:guid}/score")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> EnterScore(
        Guid matchId, ScoreRequest request, [FromServices] EnterScoreHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Sonuç, golcüler, kendi beyanın ve (organizatöre) onay listesi (Dilim 30). Giriş yapmış herkes görür, kadro gibi. 404 maç yok.
    /// </summary>
    [HttpGet("{matchId:guid}/stats")]
    [ProducesResponseType<MatchStatsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MatchStatsResponse>> GetStats(
        Guid matchId, [FromServices] GetMatchStatsHandler handler, CancellationToken cancellationToken) =>
        MatchStatsResponse.From(await handler.HandleAsync(new GetMatchStatsQuery(User.GetActorId(), matchId), cancellationToken));

    /// <summary>
    /// Kendi golün ve asistin (Dilim 30): "geldi" olan herkes yalnızca kendisininkini yazar, tamamlandıktan sonra 7 gün, onaylanana kadar
    /// değiştirebilir. 204. 400 <c>stats.incomplete</c>, <c>stats.invalid_value</c>; 403 <c>stats.not_participant</c>; 404; 409
    /// <c>stats.not_present</c>, <c>stats.already_approved</c>, <c>stats.window_closed</c>, <c>stats.match_not_completed</c>.
    /// </summary>
    [HttpPut("{matchId:guid}/stats/mine")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeclareStats(
        Guid matchId, DeclareStatsRequest request, [FromServices] DeclareStatsHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Onayla ya da düzelt (Dilim 30): yalnızca organizatör, hepsi ya da hiçbiri; +1'lerin golü de burada. 204. 409
    /// <c>stats.score_required</c> (önce skor), <c>stats.exceeds_score</c> (<c>overflows</c> hangi takımda neyin kaç fazla olduğunu
    /// söyler), <c>stats.declaration_changed</c>, <c>stats.not_declared</c>, <c>stats.window_closed</c> (14 gün).
    /// </summary>
    [HttpPut("{matchId:guid}/stats/approvals")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApproveStats(
        Guid matchId, ApproveStatsRequest request, [FromServices] ApproveStatsHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Organizatör yoklamayı toplu girer ya da düzeltir (tamamlandıktan sonra 48 saat). 204. Hepsi ya da hiçbiri.
    /// 400 şekil (boş liste, aynı oyuncu iki kez, NotRecorded) ya da organizatörün kendi satırı; 403 organizatör
    /// değil; 404 maç yok; 409 maç tamamlanmamış, pencere kapanmış ya da listedeki biri kadroda değil.
    /// </summary>
    [HttpPut("{matchId:guid}/attendance")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RecordAttendance(
        Guid matchId, RecordAttendanceRequest request, [FromServices] RecordAttendanceHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Yoklama (G3): organizatör bütün kadroyu, kadrodaki oyuncu yalnızca kendi satırını görür. 403 kadroda değil;
    /// 404 maç yok. Tamamlanmamış maçta herkes NotRecorded ve <c>editableUntil</c> null.
    /// </summary>
    [HttpGet("{matchId:guid}/attendance")]
    [ProducesResponseType<AttendanceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AttendanceResponse>> GetAttendance(
        Guid matchId, [FromServices] GetAttendanceHandler handler, CancellationToken cancellationToken) =>
        AttendanceResponse.From(await handler.HandleAsync(new GetAttendanceQuery(User.GetActorId(), matchId), cancellationToken));

    /// <summary>
    /// Kadrodaki oyuncu, aynı maçta "geldi" olan bir başkasına 1–5 puan verir; tamamlandıktan sonra 7 gün. 201 + <c>{ id }</c>.
    /// Puan değişmez. 400 şekil, aralık dışı puan, kendine puan; 403 kadroda değil; 404 maç yok; 409 tamamlanmamış, süre
    /// dolmuş, iki taraftan biri "geldi" değil ya da zaten puan verilmiş (çift tıklama dahil).
    /// </summary>
    [HttpPost("{matchId:guid}/ratings")]
    [ProducesResponseType<RatingCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RatingCreatedResponse>> Rate(
        Guid matchId, RatePlayerRequest request, [FromServices] RatePlayerHandler handler, CancellationToken cancellationToken)
    {
        var ratingId = await handler.HandleAsync(request.ToCommand(User.GetActorId(), matchId), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new RatingCreatedResponse(ratingId));
    }

    /// <summary>
    /// Kendi puan sayfan: puan verebilir misin, ne zamana kadar, kime ve kime kaç verdin. Yalnızca kadrodaki oyuncu
    /// (403 <c>rating.not_participant</c>); 404 maç yok. Sana verilen puanlar burada yok (G4).
    /// </summary>
    // (Dilim 22: "mvp" bloğu da burada; oy POST …/mvp-vote.)
    [HttpGet("{matchId:guid}/ratings/mine")]
    [ProducesResponseType<RatingSheetResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RatingSheetResponse>> GetMyRatingSheet(
        Guid matchId, [FromServices] GetRatingSheetHandler handler, CancellationToken cancellationToken) =>
        RatingSheetResponse.From(await handler.HandleAsync(new GetRatingSheetQuery(User.GetActorId(), matchId), cancellationToken));

    /// <summary>
    /// Maçın oyuncusuna oy (Dilim 22, N22-8): <c>{ playerId }</c> ya da <c>{ guestId }</c>. 204. Herkes oy verince sonuç hemen
    /// açıklanır (aynı istekte), yoksa 48 saat dolunca arka plan işi açıklar. 400 şekil, kendine oy (<c>mvp.self_vote</c>);
    /// 403 kadroda değil; 404 maç yok; 409 tamamlanmamış, oylama kapalı (<c>mvp.voting_closed</c>), "geldi" değilsin, aday
    /// "geldi" değil (<c>mvp.candidate_not_present</c>), zaten oy verdin (<c>mvp.already_voted</c>).
    /// </summary>
    [HttpPost("{matchId:guid}/mvp-vote")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> VoteMvp(
        Guid matchId, MvpVoteRequest request, [FromServices] Halisaha.Application.Commands.Mvp.VoteMvpHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// "Her hafta tekrarla" (Dilim 35), organizatör: <c>{ "enabled": true }</c>. 204. Açıkken maç başladıktan 2 saat sonra haftaya aynı
    /// saatte yenisi açılır ve eski kadroya sorulur. 400 alan yok; 403 organizatör değil; 404 maç yok; 409 haftayanın maçı açılmış
    /// (<c>match.next_week_opened</c>) ya da maç 7 günden eski (<c>match.weekly_window_closed</c>).
    /// </summary>
    [HttpPut("{matchId:guid}/weekly")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetWeekly(
        Guid matchId, WeeklyRequest request, [FromServices] SetWeeklyHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SetWeeklyCommand(User.GetActorId(), matchId, request.Enabled!.Value), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Organizatör kapasiteyi değiştirir. 204. 400 şekil ya da kapasite kuralı; 403 organizatör değil; 404 maç yok;
    /// 409 maç açık değil, başlamış ya da kapasite kadroya yetmiyor.
    /// </summary>
    [HttpPut("{matchId:guid}/capacity")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateCapacity(
        Guid matchId, UpdateCapacityRequest request, [FromServices] UpdateMatchCapacityHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Kadro düzeni (Dilim 16): organizatör dizilişleri ve oyuncuların yerini bütün hâliyle kaydeder. 204. 400 şekil ya da düzen
    /// kuralı (<c>lineup.*</c>: diziliş, rakip yarısı, takım dolu, yer yok, aynı yer); 403 organizatör değil; 404 maç yok;
    /// 409 maç açık değil, başlamış ya da kadro değişmiş (<c>lineup.roster_changed</c>).
    /// </summary>
    [HttpPut("{matchId:guid}/lineup")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ArrangeLineup(
        Guid matchId, ArrangeLineupRequest request, [FromServices] ArrangeLineupHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// "Böyle mi oynadınız?" (Dilim 22, N22-1 C): organizatör maç bitince oynanan kadroyu onaylar ya da düzeltir. Gövde yoksa
    /// (ya da <c>placements</c> yoksa) "evet, böyle oynadık"; varsa <c>PUT …/lineup</c> ile aynı gövdede bütün kadro. 204.
    /// 400 şekil ya da düzen kuralı (<c>lineup.played_incomplete</c>: herkesin yeri olmalı); 403 organizatör değil; 404 maç yok;
    /// 409 tamamlanmamış, 48 saat geçmiş, fotoğrafı yok ya da kadroda olmayan biri var.
    /// </summary>
    [HttpPut("{matchId:guid}/played-lineup")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmPlayedLineup(
        Guid matchId, ArrangeLineupRequest? request, [FromServices] ConfirmPlayedLineupHandler handler, CancellationToken cancellationToken)
    {
        var actorId = User.GetActorId();
        var correction = request?.Placements is null ? null : request.ToCommand(actorId, matchId);
        await handler.HandleAsync(new ConfirmPlayedLineupCommand(actorId, matchId, correction), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Takımları dengele (Dilim 18): öneri, HİÇBİR ŞEY YAZILMAZ. 200 + önerilen kadro ve takım düzeyinde açıklama; "Uygula" mevcut
    /// <c>PUT …/lineup</c>'tır. 400 şekil (+1 seviyesi 1–5, aynı +1 iki kez); 403 organizatör değil; 404 maç yok; 409 maç açık
    /// değil, başlamış, rakipli (<c>lineup.balance_mixed_only</c>), iki üyeden az (<c>lineup.balance_too_few</c>) ya da seviyesi
    /// verilen +1 maçta yok (<c>lineup.roster_changed</c>). Gövde POST, çünkü +1 seviyeleri isteğe bağlı bir liste.
    /// </summary>
    [HttpPost("{matchId:guid}/lineup/balance-preview")]
    [ProducesResponseType<BalancePreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BalancePreviewResponse>> PreviewBalance(
        Guid matchId, BalancePreviewRequest? request, [FromServices] PreviewTeamBalanceHandler handler, CancellationToken cancellationToken) =>
        BalancePreviewResponse.From(await handler.HandleAsync(
            (request ?? new BalancePreviewRequest(null)).ToQuery(User.GetActorId(), matchId), cancellationToken));

    /// <summary>
    /// Taslağın dengesi (Dilim 25): organizatör öneriyi elle değiştirdikçe puan. HİÇBİR ŞEY YAZILMAZ. Gövde <c>PUT …/lineup</c>'ınki
    /// + isteğe bağlı <c>guestLevels</c>. 200 <c>{ total, criteria }</c>. 400 şekil ya da düzen kuralı (<c>lineup.*</c>); 403
    /// organizatör değil; 404 maç yok; 409 önizlemedeki gibi ya da taslakta kadroda olmayan biri (<c>lineup.roster_changed</c>).
    /// </summary>
    [HttpPost("{matchId:guid}/lineup/balance-score")]
    [ProducesResponseType<BalanceScoreResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BalanceScoreResponse>> ScoreBalance(
        Guid matchId, BalanceScoreRequest request, [FromServices] ScoreTeamBalanceHandler handler, CancellationToken cancellationToken) =>
        BalanceScoreResponse.From(await handler.HandleAsync(request.ToQuery(User.GetActorId(), matchId), cancellationToken));

    /// <summary>"Otomatiğe dön" (Dilim 16): düzen silinir, sahayı kural kurar. 204. 403 organizatör değil; 404; 409 açık değil ya da başlamış.</summary>
    [HttpDelete("{matchId:guid}/lineup")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ResetLineup(Guid matchId, [FromServices] ResetLineupHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ResetLineupCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Organizatör bir oyuncuyu kadrodan çıkarır (Dilim 16). <c>playerId</c> kadro cevabında yalnızca organizatöre döner. 204.
    /// 403 organizatör değil; 404 maç yok ya da oyuncu kadroda değil (<c>match.participant_not_found</c>); 409 maç açık değil,
    /// başlamış ya da organizatör kendini çıkarıyor. Oyuncu bu maça yeniden başvuramaz; organizatör davet edebilir.
    /// </summary>
    [HttpDelete("{matchId:guid}/participants/{playerId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveFromRoster(
        Guid matchId, Guid playerId, [FromServices] RemoveFromRosterHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RemoveFromRosterCommand(User.GetActorId(), matchId, playerId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Tek maç; giriş yapmış herkes görür (maç ilanı herkese açık). İptal edilmiş ya da bitmiş maç da döner. <c>viewer</c>
    /// bloğu isteyenin kendi durumu ve basabileceği düğmeler (Dilim 13). 404 maç yok; Id Guid değilse route eşleşmez, yine 404.
    /// </summary>
    [HttpGet("{matchId:guid}")]
    [ProducesResponseType<MatchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MatchResponse>> GetById(
        Guid matchId, [FromServices] GetMatchHandler handler, CancellationToken cancellationToken)
    {
        var match = await handler.HandleAsync(new GetMatchQuery(matchId, User.GetActorId()), cancellationToken);
        return MatchResponse.From(match);
    }

    /// <summary>
    /// Maçı düzenle (Dilim 38): saha, saat, açıklama, ücret; tam güncelleme. 204. Saat, saha ya da ücret değiştiyse kadro ve cevap
    /// bekleyenler bildirim alır. 400 <c>validation.failed</c>, <c>match.start_in_past</c>, <c>match.start_too_far</c>,
    /// <c>match.invalid_price</c>, <c>match.venue_not_found</c>; 403 <c>match.not_organizer</c>; 404; 409 <c>match.not_open</c>,
    /// <c>match.started</c>, <c>match.venue_inactive</c>.
    /// </summary>
    [HttpPut("{matchId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Edit(
        Guid matchId, EditMatchRequest request, [FromServices] EditMatchHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// "Var mısın?" (Karar 42-6): takımın üyesi <c>{ "coming": true }</c>. 204. "Varım" kadroya girmek değildir, kadroyu yönetici seçer;
    /// "yokum" kadrodaysa çıkarır. 400 alan yok; 403 <c>match.not_squad_member</c>; 404; 409 takım maçı değil, başlamış ya da organizatör "yokum" diyemez.
    /// </summary>
    [HttpPut("{matchId:guid}/answer")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Answer(
        Guid matchId, AnswerRequest request, [FromServices] AnswerSquadMatchHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new AnswerSquadMatchCommand(User.GetActorId(), matchId, request.Coming), cancellationToken);
        return NoContent();
    }

    /// <summary>Kadro seçme ekranı: kim "varım" dedi, geçen maçta kim vardı. Yalnızca kaptan ve yardımcıları (403); takım maçı değilse 404.</summary>
    [HttpGet("{matchId:guid}/squad-roster")]
    [ProducesResponseType<SquadRosterResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SquadRosterResult>> GetSquadRoster(
        Guid matchId, [FromServices] GetSquadRosterHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(new GetSquadRosterQuery(User.GetActorId(), matchId), cancellationToken));

    /// <summary>
    /// Kadroyu açıklar ya da değiştirir (Karar 42-6): <c>{ playerIds, listOpenSpots }</c>. 204. Organizatör listede olmasa da kadroda kalır.
    /// <c>listOpenSpots</c>: boş yerler aramada görünür. 403 yönetici değil; 409 <c>match.player_not_coming</c>, <c>match.full</c>.
    /// </summary>
    [HttpPut("{matchId:guid}/squad-roster")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AnnounceSquadRoster(
        Guid matchId, AnnounceRosterRequest request, [FromServices] AnnounceSquadRosterHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(
            new AnnounceSquadRosterCommand(User.GetActorId(), matchId, request.PlayerIds, request.ListOpenSpots), cancellationToken);
        return NoContent();
    }

    /// <summary>Takım maçını başka bir yöneticiye devreder (organizatör ya da kaptan): <c>{ playerId }</c>. 204. 409 <c>match.successor_not_manager</c>.</summary>
    [HttpPut("{matchId:guid}/organizer")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> HandOver(
        Guid matchId, SquadPlayerRequest request, [FromServices] HandOverMatchHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new HandOverMatchCommand(User.GetActorId(), matchId, request.PlayerId), cancellationToken);
        return NoContent();
    }
}

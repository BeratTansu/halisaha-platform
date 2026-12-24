using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Me;
using Halisaha.Application.Commands.Me;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.Players;
using Halisaha.Application.Queries.Requests;
using Halisaha.Application.Queries.Suggestions;
using Halisaha.Api.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Giriş yapmış kullanıcının kendisi. Bilerek <c>[Authorize]</c> yok: korumayı fallback policy sağlar (her endpoint
/// varsayılan olarak giriş ister). Token yoksa ya da geçersizse istek buraya hiç ulaşmaz (401).
/// </summary>
[ApiController]
[Route("api/me")]
public sealed class MeController : ControllerBase
{
    /// <summary>
    /// 200 + MeResponse. 401 auth.unauthenticated: token yok, geçersiz ya da sahibi sistemde yok (auth sözleşmesi,
    /// Karar 11). 404 yok: bu adres her zaman var.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MeResponse>> Get([FromServices] GetMeHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetMeQuery(User.GetActorId()), cancellationToken);

        return Ok(MeResponse.From(result));
    }

    /// <summary>
    /// Kendi telefonun ve "telefonumu kadroma göster" (Dilim 14, G2). 204; istemci sonra <c>GET /api/me</c>'yi yeniden okur.
    /// 400 <c>validation.failed</c>: numara biçimi, eksik <c>showOnRoster</c> ya da numarasız <c>showOnRoster: true</c>.
    /// Boş numara = sil. 401 token'ın sahibi yok.
    /// </summary>
    [HttpPut("phone")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> UpdatePhone(
        UpdatePhoneRequest request, [FromServices] UpdatePhoneHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId()), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Kendi profilin (Dilim 17, K1): ad, soyad, hatlar (Dilim 22: taraf, ikinci hat), ilçe; tek istek, tek transaction.
    /// Seviye burada yok (profil sorularından). 204; istemci sonra <c>GET /api/me</c>'yi yeniden okur. 400
    /// <c>validation.failed</c> (boş/uzun ad, eksik alan), <c>profile.invalid_position</c>, <c>profile.invalid_side</c>,
    /// <c>profile.invalid_secondary_position</c>, <c>profile.district_not_found</c>.
    /// 403 <c>profile.required</c>: oyuncu profili yok (admin). E-posta değişmez (Dilim 22).
    /// </summary>
    [HttpPut("profile")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> UpdateProfile(
        UpdateProfileRequest request, [FromServices] UpdateProfileHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId()), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// İstatistiklerim (Dilim 30): toplamlar ve oynadığım maçlar, yeniden eskiye, sayfada 10. Yalnızca onaylanmış gol ve asist sayılır;
    /// bekleyen, satırında "onay bekliyor". 400 <c>stats.invalid_page</c>; 403 <c>profile.required</c>.
    /// </summary>
    [HttpGet("stats")]
    [ProducesResponseType<MyStatsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<MyStatsResponse>> Stats(
        [FromQuery] int? page, [FromServices] Application.Queries.Stats.GetMyStatsHandler handler, CancellationToken cancellationToken) =>
        MyStatsResponse.From(await handler.HandleAsync(new Application.Queries.Stats.GetMyStatsQuery(User.GetActorId(), page), cancellationToken));

    /// <summary>Pozisyonunu seç (Dilim 37, ilk başvuruda): <c>{ position }</c>. 204. 400 bilinmeyen pozisyon; 403 <c>profile.required</c>.</summary>
    [HttpPut("position")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ChoosePosition(
        ChoosePositionRequest request, [FromServices] ChoosePositionHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ChoosePositionCommand(User.GetActorId(), request.Position), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Formanı seç (Dilim 29): hazır avatarın rengi ve numarası (1–99); ikisi de <c>null</c> formayı kaldırır. 204. 400
    /// <c>validation.failed</c> (bilinmeyen renk adı), <c>profile.jersey_incomplete</c>, <c>profile.invalid_jersey_number</c>;
    /// 403 <c>profile.required</c>. Kadroda ve arkadaş listesinde adının yanında görünür.
    /// </summary>
    [HttpPut("jersey")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ChooseJersey(
        ChooseJerseyRequest request, [FromServices] ChooseJerseyHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId()), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Profil soruların (Dilim 22, N22-5): cevaplar, hatlar ve seviyenin hesabı. 200. 403 <c>profile.required</c>: oyuncu
    /// profili yok (admin) ya da hesap silinmiş. Yalnızca kendisi.
    /// </summary>
    [HttpGet("assessment")]
    [ProducesResponseType<AssessmentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AssessmentResponse>> Assessment(
        [FromServices] GetAssessmentHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetAssessmentQuery(User.GetActorId()), cancellationToken);
        return Ok(AssessmentResponse.From(result));
    }

    /// <summary>
    /// Profil sorularını cevapla (Dilim 22): hat, taraf, ikinci hat ve bütün cevaplar birlikte; seviye sunucuda hesaplanır,
    /// gövdede yok. 200 + hesabın dökümü. Tekrar cevaplanabilir. 400 <c>validation.failed</c> (eksik alan, bilinmeyen soru
    /// adı), <c>assessment.missing_answer</c>, <c>assessment.unexpected_answer</c> (kaleci olmayanın kalecilik cevabı),
    /// <c>assessment.invalid_answer</c>, <c>profile.invalid_secondary_position</c>, <c>profile.invalid_side</c>.
    /// 403 <c>profile.required</c>.
    /// </summary>
    [HttpPut("assessment")]
    [ProducesResponseType<AssessmentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AssessmentResponse>> SubmitAssessment(
        SubmitAssessmentRequest request, [FromServices] SubmitAssessmentHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request.ToCommand(User.GetActorId()), cancellationToken);
        return Ok(AssessmentResponse.From(result));
    }

    /// <summary>
    /// Hesap silmenin önizlemesi (Dilim 17, 17-2 B): iptal edilecek maçlar (organizatörüsün), ayrılacağın maçlar, geri
    /// çekilecek başvurular, reddedilecek davetler, oynadığın maç sayısı. Yalnızca okur. 403 <c>profile.required</c>.
    /// </summary>
    [HttpGet("deletion-preview")]
    [ProducesResponseType<DeletionPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DeletionPreviewResponse>> DeletionPreview(
        [FromServices] GetDeletionPreviewHandler handler, CancellationToken cancellationToken)
    {
        var preview = await handler.HandleAsync(new GetDeletionPreviewQuery(User.GetActorId()), cancellationToken);
        return Ok(DeletionPreviewResponse.From(preview));
    }

    /// <summary>
    /// Hesabı sil (Dilim 17, K6–K10): anonimleştirme. Parolayla onaylanır. 204 ve oturum çerezi silinir; bütün oturumlar
    /// kapanır. 400 <c>validation.failed</c> (boş parola), <c>auth.wrong_password</c> (sayacı artırır). 403
    /// <c>profile.required</c> (admin ya da zaten silinmiş). 409 bir maçın durumu tam o anda değiştiyse (ör. başladı).
    /// 429 <c>auth.locked_out</c> ya da <c>system.rate_limited</c> (IP limiti login ile ortak).
    /// </summary>
    [HttpPost("deletion")]
    [EnableRateLimiting(AuthRateLimiting.PolicyName)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Delete(
        DeleteAccountRequest request, [FromServices] DeleteAccountHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId()), cancellationToken);

        // Çerezin yolu /api/auth; silme cevabı her adresten verilebilir (Set-Cookie aynı ad ve yolla).
        RefreshTokenCookie.Delete(Response);
        return NoContent();
    }

    /// <summary>
    /// Gelen davetlerim (Dilim 10): bekleyen, maçı başlamamış davetler, en erken maç üstte. Her birinde maçın görünen
    /// durumu (Open, Full, Cancelled) ve eksik oyuncu sayısı. Cevap: <c>POST /api/matches/{matchId}/requests/{invitationId}/accept|reject</c>.
    /// </summary>
    [HttpGet("invitations")]
    [ProducesResponseType<IReadOnlyList<MyInvitationResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<MyInvitationResponse>>> Invitations(
        [FromServices] ListMyInvitationsHandler handler, CancellationToken cancellationToken)
    {
        var invitations = await handler.HandleAsync(new ListMyInvitationsQuery(User.GetActorId()), cancellationToken);
        return Ok(invitations.Select(MyInvitationResponse.From).ToList());
    }

    /// <summary>
    /// Başvurularım (Dilim 10): gönderdiğim, cevap bekleyen, maçı başlamamış başvurular, en erken maç üstte. Davetlerle
    /// aynı şekil. Geri çekme: <c>POST /api/matches/{matchId}/requests/{applicationId}/withdraw</c>.
    /// </summary>
    [HttpGet("applications")]
    [ProducesResponseType<IReadOnlyList<MyApplicationResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<MyApplicationResponse>>> Applications(
        [FromServices] ListMyApplicationsHandler handler, CancellationToken cancellationToken)
    {
        var applications = await handler.HandleAsync(new ListMyApplicationsQuery(User.GetActorId()), cancellationToken);
        return Ok(applications.Select(MyApplicationResponse.From).ToList());
    }

    /// <summary>
    /// Maçlarım (Dilim 10). <c>?when=upcoming</c> (varsayılan): kadrodaki açık, başlamamış maçlarım, en erken üstte.
    /// <c>?when=past</c>: başlamış, tamamlanmış ya da iptal edilmiş maçlarım kendi yoklamamla, artı cevap vermeden
    /// kaçırdığım davetler; en yeni üstte. <c>page</c>, <c>pageSize</c> aramadaki gibi. 400 bilinmeyen <c>when</c> ya da sayfa.
    /// </summary>
    [HttpGet("matches")]
    [ProducesResponseType<MyMatchesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MyMatchesResponse>> Matches(
        [FromQuery] string? when, [FromQuery] int? page, [FromQuery] int? pageSize,
        [FromServices] ListMyMatchesHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ListMyMatchesQuery(User.GetActorId(), when, page, pageSize), cancellationToken);
        return Ok(MyMatchesResponse.From(result));
    }

    /// <summary>
    /// Birlikte oynadıklarım (Dilim 10): tamamlanmış bir maçta ikimizin de "geldi" olduğu oyuncular, en son oynanan
    /// üstte, en fazla 50. Herkes "Ad S."; seviye, özet, iletişim yok. Davet ekranının listesi. Profili olmayan için boş.
    /// </summary>
    [HttpGet("teammates")]
    [ProducesResponseType<IReadOnlyList<TeammateResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<TeammateResponse>>> Teammates(
        [FromServices] ListTeammatesHandler handler, CancellationToken cancellationToken)
    {
        var teammates = await handler.HandleAsync(new ListTeammatesQuery(User.GetActorId()), cancellationToken);
        return Ok(teammates.Select(TeammateResponse.From).ToList());
    }

    /// <summary>
    /// Sana uygun maçlar (Dilim 20): aynı ildeki, ilişkin olmayan katılınabilir maçlar, uygunluk puanına göre, en fazla 5, her
    /// birinde en fazla iki gerekçe. Kurallı ve LLM'siz; hiçbir şey yazmaz. Yalnızca kendi profilin ve geçmişin kullanılır.
    /// Profili olmayan ya da silinmiş hesap için boş liste.
    /// </summary>
    [HttpGet("match-suggestions")]
    [ProducesResponseType<IReadOnlyList<MatchSuggestionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<MatchSuggestionResponse>>> MatchSuggestions(
        [FromServices] SuggestMatchesHandler handler, CancellationToken cancellationToken)
    {
        var suggestions = await handler.HandleAsync(new SuggestMatchesQuery(User.GetActorId()), cancellationToken);
        return Ok(suggestions.Select(MatchSuggestionResponse.From).ToList());
    }
}

namespace Halisaha.Application.Authorization;

/// <summary>
/// Identity rol adlarının tek yeri. Rolü veren (ilk admin komutu), token'a yazan (login) ve isteyen
/// (<c>[Authorize(Roles = Roles.Admin)]</c>) aynı sabiti kullanır; olmasaydı bir yerde "admin" yazılması rolü
/// sessizce eşleşmez yapardı. Application'da durur: Api de Infrastructure da onu görür, Domain rol bilmez (Karar 2).
/// <c>const</c>: attribute argümanı derleme anında bilinen bir değer olmak zorunda.
/// </summary>
public static class Roles
{
    /// <summary>Sahaları yönetir. Oyuncu profili yoktur (Karar 2, Karar 5).</summary>
    public const string Admin = "Admin";
}

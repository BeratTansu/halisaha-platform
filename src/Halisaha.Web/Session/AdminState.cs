using Halisaha.Web.Api;

namespace Halisaha.Web.Session;

/// <summary>
/// Yönetici panelinin sayfalar arası durumu (Dilim 36a): menüdeki açık şikâyet sayısı ve bir sayfanın ötekine bıraktığı tek cümle
/// ("Arena eklendi.").
/// </summary>
public sealed class AdminState(AdminClient admin)
{
    private string? notice;

    public int OpenReports { get; private set; }

    public event Action? Changed;

    /// <summary>Sayı okunamazsa olduğu gibi kalır.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (await admin.OpenReportCountAsync(cancellationToken) is { } count && count != OpenReports)
        {
            OpenReports = count;
            Changed?.Invoke();
        }
    }

    public void LeaveNotice(string text) => notice = text;

    /// <summary>Bırakılan cümle, bir kez.</summary>
    public string? TakeNotice()
    {
        var text = notice;
        notice = null;
        return text;
    }
}

using System.Reflection;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Kaydı sınanan ama çağrılmayan port: çağrılırsa test düşer. Davranışları gerçek veritabanıyla Api testlerinde.</summary>
public class Unused : DispatchProxy
{
    public static T Of<T>()
        where T : class => Create<T, Unused>();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        throw new NotSupportedException($"{targetMethod?.Name} was not expected in this test.");
}

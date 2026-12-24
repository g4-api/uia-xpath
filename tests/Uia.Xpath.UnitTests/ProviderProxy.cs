using System.Reflection;

namespace Uia.Xpath.UnitTests;

/// <summary>
/// Supplies deterministic UIA pattern responses for interfaces missing from the Windows Forms fixture.
/// </summary>
internal class ProviderProxy : DispatchProxy
{
    #region *** Fields       ***

    // Each generated proxy owns one handler, including any simulated COM output arguments.
    private Func<string, object?[], object?> _handler = null!;

    #endregion

    #region *** Methods      ***

    // Keep fake providers local to one test. No COM registration or desktop process is required.
    internal static T NewProvider<T>(Func<string, object?[], object?> handler) where T : class
    {
        // The runtime generates the proxy type, so the handler has to be set after creation.
        var provider = Create<T, ProviderProxy>();
        ((ProviderProxy)(object)provider)._handler = handler;

        // The handler is set, so the proxy can answer its first call.
        return provider;
    }

    /// <inheritdoc />
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        // Pass the original array so the handler can write COM output arguments into it.
        return _handler(targetMethod!.Name, args ?? []);
    }

    #endregion
}

using Sitecore.Diagnostics;

namespace Axlis.ORM.Bridge.GlassMapper;

/// <summary>Writes to the log of Sitecore.</summary>
internal class BridgeLog
{
    private const string Prefix = "Axlis.ORM.Bridge.GlassMapper: ";

    /// <summary>Writes a warning.</summary>
    public virtual void Warn(string message) => Log.Warn(Prefix + message, this);
}

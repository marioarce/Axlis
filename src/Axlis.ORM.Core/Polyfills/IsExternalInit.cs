// 'init' needs this type, which .NET Framework and netstandard2.0 do not have. On .NET it is forwarded: an assembly
// that was compiled against the netstandard2.0 build looks for it here, and cannot set 'init' properties without it.
#if NET5_0_OR_GREATER
using System.Runtime.CompilerServices;

[assembly: TypeForwardedTo(typeof(IsExternalInit))]
#else
namespace System.Runtime.CompilerServices;

internal static class IsExternalInit { }
#endif

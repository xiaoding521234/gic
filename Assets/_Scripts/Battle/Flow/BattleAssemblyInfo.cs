#if UNITY_EDITOR
using System.Runtime.CompilerServices;

// Let Edit Mode regressions assert simulation internals without widening the runtime API.
[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]
#endif

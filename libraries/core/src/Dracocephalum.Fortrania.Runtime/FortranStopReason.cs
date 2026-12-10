// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>Why a FORTRAN program ended itself, as a <see cref="FortranStopException"/> says it.</summary>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
enum FortranStopReason
{
    /// <summary>A <c>STOP</c> statement.</summary>
    Stop,

    /// <summary><c>CALL EXIT</c>, the procedure of a compiler's library.</summary>
    Exit,

    /// <summary>A <c>PAUSE</c> statement that nothing had the program resume after.</summary>
    Pause,
}

// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// A provider that hands every request on to another, for a host to derive
/// from and override what it wants done before or after: an <c>OPEN</c>
/// logged, a name changed, some requests refused. It is how a provider of
/// the runtime's, which is sealed, is extended.
/// </summary>
/// <remarks>
/// A file is the same file as one already connected only where the same
/// provider opened both, so a wrapped provider and the bare one are two
/// to the runtime. Put one of them among a <see cref="FortranIO"/>'s
/// providers, not both.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
abstract class DelegatingFortranFileProvider : IFortranFileProvider
{
    /// <summary>Initializes a new instance of the <see cref="DelegatingFortranFileProvider"/> class.</summary>
    /// <param name="inner">The provider every request is handed on to.</param>
    protected DelegatingFortranFileProvider(IFortranFileProvider inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        Inner = inner;
    }

    /// <summary>Gets the provider every request is handed on to.</summary>
    public IFortranFileProvider Inner { get; }

    /// <inheritdoc/>
    public virtual bool CanProvide(in FortranFileRequest request) => Inner.CanProvide(in request);

    /// <inheritdoc/>
    public virtual bool Exists(in FortranFileRequest request) => Inner.Exists(in request);

    /// <inheritdoc/>
    public virtual string Identify(in FortranFileRequest request) => Inner.Identify(in request);

    /// <inheritdoc/>
    public virtual FortranFile Open(in FortranFileRequest request) => Inner.Open(in request);

    /// <inheritdoc/>
    public virtual void Delete(in FortranFileRequest request) => Inner.Delete(in request);
}

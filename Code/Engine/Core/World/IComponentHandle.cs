// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.World;

/// <summary>A <see cref="Component{T}"/>, for code that knows the component's type at run time alone.</summary>
internal interface IComponentHandle
{
    Entity Entity { get; }
}

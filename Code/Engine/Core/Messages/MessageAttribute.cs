// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Messages;

/// <summary>A struct sent as a message, which the scripting API lists as an event a graph can hear: its fields are
/// what it carries.
/// <code>
/// [Message]
/// public readonly record struct Opened(float Speed);
/// </code></summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class MessageAttribute : Attribute;

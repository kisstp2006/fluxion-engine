// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel.Tests;

/// <summary>Counts what holds and ends the run at what does not.</summary>
sealed class Checks
{
    private int _passed;

    public int Passed => _passed;

    public void That(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("check failed: " + what);
        Interlocked.Increment(ref _passed);
    }

    public void Same<T>(T found, T wanted, string what) =>
        That(EqualityComparer<T>.Default.Equals(found, wanted), $"{what}: it is \"{found}\", not \"{wanted}\"");

    /// <summary>That it throws, with each of these words in its message.</summary>
    public void Throws<TException>(Action act, string what, params string[] words) where TException : Exception
    {
        try
        {
            act();
        }
        catch (TException error)
        {
            foreach (var word in words) That(error.Message.Contains(word, StringComparison.Ordinal), $"{what}: \"{error.Message}\" says {word}");
            return;
        }
        That(false, what + " throws");
    }
}

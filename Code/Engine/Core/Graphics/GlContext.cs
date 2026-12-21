// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Platform;
using RhiBackend = Fluxion.Rhi.Backend;

namespace Fluxion.Core.Graphics;

/// <summary>The OpenGL or OpenGL ES context a window was made with, in the form the RHI draws on: a
/// <c>fx_rhi_gl_hooks</c> that finds the driver's functions, makes the context current, says the framebuffer's size and
/// swaps the buffers, all through the window. The RHI owns none of it, so this lives as long as the device does.</summary>
internal sealed unsafe class GlContext : IDisposable
{
    /// <summary>The version an OpenGL window is made with.</summary>
    private const byte GlMajor = 3, GlMinor = 3;
    /// <summary>The version an OpenGL ES window is made with.</summary>
    private const byte EsMajor = 3, EsMinor = 0;
    private const int SwapEveryRefresh = 1, SwapAtOnce = 0;

    /// <summary>A <c>fx_rhi_gl_hooks</c>: the context, then get_proc_address, swap_buffers, framebuffer_size and
    /// make_current.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeHooks
    {
        public nint Context;
        public delegate* unmanaged<nint, byte*, nint> GetProcAddress;
        public delegate* unmanaged<nint, void> SwapBuffers;
        public delegate* unmanaged<nint, uint*, void> FramebufferSize;
        public delegate* unmanaged<nint, void> MakeCurrent;
    }

    private readonly Window _window;
    /// <summary>The connection to the window system a context of its own made, null where the game's own window made it.</summary>
    private readonly Context? _ownedContext;
    private readonly NativeHooks* _hooks;
    private GCHandle _self;

    private GlContext(Window window, Context? ownedContext)
    {
        _window = window;
        _ownedContext = ownedContext;
        _self = GCHandle.Alloc(this);
        _hooks = (NativeHooks*)NativeMemory.AllocZeroed((nuint)sizeof(NativeHooks));
        _hooks->Context = GCHandle.ToIntPtr(_self);
        _hooks->GetProcAddress = &FindFunction;
        _hooks->SwapBuffers = &Swap;
        _hooks->FramebufferSize = &SizeOf;
        _hooks->MakeCurrent = &MakeCurrent;
    }

    /// <summary>Whether <paramref name="backend"/> draws through a context a window made.</summary>
    public static bool IsGlBackend(RhiBackend backend) => backend is RhiBackend.Gl or RhiBackend.Gles;

    /// <summary>What the window is made with to draw through <paramref name="backend"/>: OpenGL 3.3 core, or ES 3.0.</summary>
    public static GlConfig ConfigFor(RhiBackend backend)
    {
        var config = GlConfig.Default;
        if (backend == RhiBackend.Gles)
            (config.Api, config.Major, config.Minor, config.Profile) = (GlApi.OpenGLES, EsMajor, EsMinor, GlProfile.Any);
        else
            (config.Api, config.Major, config.Minor, config.Profile) = (GlApi.OpenGL, GlMajor, GlMinor, GlProfile.Core);
        return config;
    }

    /// <summary>Makes <paramref name="window"/>'s context current on this thread and wraps it.</summary>
    public static GlContext Of(Window window)
    {
        window.MakeCurrent();
        return new GlContext(window, null);
    }

    /// <summary>A context on a window nobody sees, in a connection to the window system of its own: what a device with
    /// no window of the game's draws on, for a picture to save.</summary>
    public static GlContext Hidden(RhiBackend backend, uint width, uint height)
    {
        var context = Context.Create(Backend.Auto);
        try
        {
            var window = context.CreateWindow(new WindowOptions
            {
                Title = "fluxion", Width = width, Height = height, Resizable = false, Decorated = false, Visible = false, Gl = ConfigFor(backend),
            });
            window.MakeCurrent();
            return new GlContext(window, context);
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    /// <summary>The <c>fx_rhi_gl_hooks</c> to hand the device as it opens.</summary>
    public nint Pointer => (nint)_hooks;

    /// <summary>Whether frames wait for the display. The RHI leaves the swap interval of the device's own context to
    /// the window, so this is where it is set.</summary>
    public void SetVerticalSync(bool waits)
    {
        try
        {
            _window.SwapInterval = waits ? SwapEveryRefresh : SwapAtOnce;
        }
        catch (PlatformException)
        {
            // A driver with no swap control draws at its own pace; there is nothing else to ask of it.
        }
    }

    public void Dispose()
    {
        if (_hooks == null) return;
        NativeMemory.Free(_hooks);
        if (_self.IsAllocated) _self.Free();
        if (_ownedContext is null) return;
        _window.Destroy();
        _ownedContext.Dispose();
    }

    private static GlContext Of(nint context) => (GlContext)GCHandle.FromIntPtr(context).Target!;

    [UnmanagedCallersOnly]
    private static nint FindFunction(nint context, byte* name) => Of(context)._window.GetProcAddress(Marshal.PtrToStringUTF8((nint)name)!);

    [UnmanagedCallersOnly]
    private static void Swap(nint context)
    {
        try
        {
            Of(context)._window.SwapBuffers();
        }
        catch (PlatformException)
        {
            // A frame that cannot be shown is lost; the next swap tries again.
        }
    }

    [UnmanagedCallersOnly]
    private static void SizeOf(nint context, uint* size)
    {
        var (width, height) = Of(context)._window.FramebufferSize;
        size[0] = width;
        size[1] = height;
    }

    [UnmanagedCallersOnly]
    private static void MakeCurrent(nint context)
    {
        try
        {
            Of(context)._window.MakeCurrent();
        }
        catch (PlatformException)
        {
            // The device finds out on its next call into the driver.
        }
    }
}

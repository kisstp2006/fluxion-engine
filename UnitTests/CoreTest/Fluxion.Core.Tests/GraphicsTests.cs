// SPDX-License-Identifier: BSD-3-Clause
// The GPU with no window: frames drawn on the CPU into a texture, layers in
// their order, the first clearing, and the last frame saved as a PNG.
using Fluxion.Core.Graphics;
using Fluxion.Rhi;

internal static partial class Program
{
    private sealed class Recorder(string name, int order, List<string> drawn) : RenderLayer
    {
        public override int Order => order;

        public override void Render(GraphicsDevice graphics, in RenderTarget target)
        {
            drawn.Add(name + (target.Clear is null ? "" : " cleared"));
            var list = new CommandList();
            list.BeginPass(target.Pass());
            list.EndPass();
            graphics.Device.Submit(list);
        }
    }

    private static void GraphicsCaptured()
    {
        var capture = Path.Combine(NewFolder("capture"), "frame.png");
        var options = new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, CapturePath = capture, FrameLimit = 2, Width = 64, Height = 32, UserRoot = TestUserFolder,
            ProjectRoot = NewFolder("capture-project"),
        };
        var drawn = new List<string>();
        using (var application = new GameApplication(options))
        {
            var graphics = application.Graphics!;
            Check(graphics.Capturing && graphics.Width == 64 && graphics.Height == 32, "a device with no window draws into a texture of the size asked");
            graphics.ClearColor = new Color4(1, 0, 0, 1);
            graphics.AddLayer(new Recorder("tools", RenderOrder.Tools, drawn));
            graphics.AddLayer(new Recorder("world", RenderOrder.World, drawn));
            application.Run();
            Check(drawn.SequenceEqual(["world cleared", "tools", "world cleared", "tools"]) && application.FrameCount == 2, "layers in their order, the first clearing: " + string.Join(", ", drawn));
        }
        var picture = Fluxion.Image.Image.DecodeFile(capture);
        Check(picture.Width == 64 && picture.Height == 32 && picture.Pixels[0] == 255 && picture.Pixels[1] == 0 && picture.Pixels[3] == 255, "the last frame saved as a PNG");
    }
}

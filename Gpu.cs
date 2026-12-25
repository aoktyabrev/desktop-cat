using System;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;

namespace DesktopCat;

/// <summary>The graphics device shared by all windows. Pictures go from it straight to the screen,
/// without a copy through the main memory.</summary>
static class Gpu
{
    static ID3D11Device? _device;
    static IDXGIDevice? _dxgi;
    static ID2D1Device? _draw;
    static IDCompositionDevice? _composition;

    /// <summary>Grows whenever the device is lost: everything made with the old one has to be made again.</summary>
    public static int Generation { get; private set; }

    static void Ensure()
    {
        if (_device is not null) return;
        const DeviceCreationFlags flags = DeviceCreationFlags.BgraSupport | DeviceCreationFlags.Singlethreaded | DeviceCreationFlags.PreventInternalThreadingOptimizations;
        // Without a usable graphics card (remote desktop, virtual machine) Windows draws with the processor
        if (D3D11.D3D11CreateDevice(null, DriverType.Hardware, flags, null!, out _device).Failure)
            D3D11.D3D11CreateDevice(null, DriverType.Warp, flags, null!, out _device).CheckError();
        _dxgi = _device!.QueryInterface<IDXGIDevice>();
        _draw = Canvas.Factory.CreateDevice(_dxgi);
        _composition = DComp.DCompositionCreateDevice<IDCompositionDevice>(_dxgi);
    }

    public static void Lost()
    {
        Generation++;
        _composition?.Dispose(); _draw?.Dispose(); _dxgi?.Dispose(); _device?.Dispose();
        (_composition, _draw, _dxgi, _device) = (null, null, null, null);
    }

    /// <summary>Picture of one window: two buffers with alpha, shown by the desktop compositor.</summary>
    public sealed class Screen : IDisposable
    {
        readonly IDXGISwapChain1 _chain;
        readonly IDCompositionTarget _target;
        readonly IDCompositionVisual _visual;
        public ID2D1DeviceContext Context { get; }
        public int Generation { get; } = Gpu.Generation;

        public Screen(IntPtr window, int width, int height)
        {
            Ensure();
            using (var adapter = _dxgi!.GetAdapter())
            using (var factory = adapter.GetParent<IDXGIFactory2>())
                _chain = factory.CreateSwapChainForComposition(_dxgi, new SwapChainDescription1
                {
                    Width = (uint)width, Height = (uint)height, Format = Format.B8G8R8A8_UNorm, BufferCount = 2, BufferUsage = Usage.RenderTargetOutput,
                    SwapEffect = SwapEffect.FlipSequential, AlphaMode = AlphaMode.Premultiplied, SampleDescription = new(1, 0), Scaling = Scaling.Stretch
                });
            Context = _draw!.CreateDeviceContext(DeviceContextOptions.None);
            using (var surface = _chain.GetBuffer<IDXGISurface>(0))
            using (var bitmap = Context.CreateBitmapFromDxgiSurface(surface, new BitmapProperties1(
                new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw)))
                Context.Target = bitmap;
            _composition!.CreateTargetForHwnd(window, true, out _target).CheckError();
            _visual = _composition.CreateVisual();
            _visual.SetContent(_chain);
            _target.SetRoot(_visual);
            _composition.Commit();
        }

        public bool Show() => _chain.Present(0, PresentFlags.None).Success;

        public void Dispose()
        {
            Context.Target = null!;
            Context.Dispose();
            _target.Dispose();
            _visual.Dispose();
            _chain.Dispose();
        }
    }
}

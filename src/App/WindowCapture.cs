using System.Runtime.InteropServices;
using ScreenQuestions.Core;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;

namespace ScreenQuestions;

internal static class WindowCapture
{
    public static async Task<Snapshot> TakeAsync(ZoomWindow window)
    {
        if (!GraphicsCaptureSession.IsSupported())
            throw new InvalidOperationException("Window capture is unavailable on this device.");
        var interop = GraphicsCaptureItem.As<ICaptureItemInterop>();
        var iid = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        interop.CreateForWindow(window.Handle, ref iid, out var raw);
        GraphicsCaptureItem item;
        try { item = GraphicsCaptureItem.FromAbi(raw); }
        finally { Marshal.Release(raw); }
        using var device = CreateDevice();
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device,
            DirectXPixelFormat.B8G8R8A8UIntNormalized, 1, item.Size);
        using var session = pool.CreateCaptureSession(item);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        pool.FrameArrived += (_, _) => ready.TrySetResult();
        item.Closed += OnClosed;
        try
        {
            session.IsCursorCaptureEnabled = false;
            session.StartCapture();
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(4));
            using var frame = pool.TryGetNextFrame() ?? throw new InvalidOperationException("Zoom supplied no image.");
            if (frame.ContentSize.Width != item.Size.Width || frame.ContentSize.Height != item.Size.Height)
                throw new InvalidOperationException("The Zoom window changed size.");
            var time = DateTimeOffset.Now;
            using var pixels = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);
            return new Snapshot(time, await EncodePngAsync(pixels, WindowSelection.IsMeetingWindow(window)));
        }
        finally { item.Closed -= OnClosed; }

        void OnClosed(GraphicsCaptureItem sender, object args) =>
            ready.TrySetException(new InvalidOperationException("The Zoom window closed."));
    }

    internal static async Task<byte[]> EncodePngAsync(SoftwareBitmap pixels, bool findSlide)
    {
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetSoftwareBitmap(pixels);
        if (findSlide && FindSlideCrop(pixels) is {} slide)
        {
            encoder.BitmapTransform.Bounds = new BitmapBounds
            {
                X = (uint)slide.X,
                Y = (uint)slide.Y,
                Width = (uint)slide.Width,
                Height = (uint)slide.Height
            };
        }
        await encoder.FlushAsync();
        stream.Seek(0);
        using var reader = new DataReader(stream);
        var size = checked((uint)stream.Size);
        if (await reader.LoadAsync(size) != size) throw new IOException("Incomplete screenshot.");
        var png = new byte[size];
        reader.ReadBytes(png);
        return png;
    }

    static SlideBounds? FindSlideCrop(SoftwareBitmap pixels)
    {
        if (pixels.BitmapPixelFormat != BitmapPixelFormat.Bgra8) return null;
        try
        {
            var bytes = new byte[checked(pixels.PixelWidth * pixels.PixelHeight * 4)];
            var buffer = new Windows.Storage.Streams.Buffer((uint)bytes.Length) { Length = (uint)bytes.Length };
            pixels.CopyToBuffer(buffer);
            using var reader = DataReader.FromBuffer(buffer);
            reader.ReadBytes(bytes);
            return SlideCrop.Find(bytes, pixels.PixelWidth, pixels.PixelHeight);
        }
        catch (COMException)
        {
            // Pixel inspection is optional. The original bitmap can still be encoded.
            return null;
        }
    }

    static IDirect3DDevice CreateDevice()
    {
        int hr = D3D11CreateDevice(0, 1, 0, 0x20, 0, 0, 7, out var device, out _, out var context);
        if (hr < 0) hr = D3D11CreateDevice(0, 5, 0, 0x20, 0, 0, 7, out device, out _, out context);
        Marshal.ThrowExceptionForHR(hr);
        try
        {
            var iid = new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, in iid, out var dxgi));
            try
            {
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out var projected));
                try { return MarshalInterface<IDirect3DDevice>.FromAbi(projected); }
                finally { Marshal.Release(projected); }
            }
            finally { Marshal.Release(dxgi); }
        }
        finally { Marshal.Release(context); Marshal.Release(device); }
    }

    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICaptureItemInterop { void CreateForWindow(nint hwnd, ref Guid iid, out nint result); }
    [DllImport("d3d11")] static extern int D3D11CreateDevice(nint adapter, int type, nint software, uint flags,
        nint levels, uint count, uint sdk, out nint device, out uint level, out nint context);
    [DllImport("d3d11")] static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint result);
}

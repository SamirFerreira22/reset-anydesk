using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ResetAnyDesk
{
    internal sealed class SuccessAnimation : Control
    {
        readonly BinaryReader drawing;
        readonly int width, height, sampleRate;
        readonly long[] frames;
        readonly Stopwatch clock = new Stopwatch();
        volatile string display;
        volatile bool stopped;
        int paintQueued;

        internal SuccessAnimation()
        {
            AccessibleName = I18n.Get("Success");
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            ResizeRedraw = true;

            var data = new MemoryStream();
            using (Stream resource = typeof(SuccessAnimation).Assembly.GetManifestResourceStream("Success.frames.gz"))
            using (var compressed = new GZipStream(resource, CompressionMode.Decompress))
                compressed.CopyTo(data);
            data.Position = 0;
            drawing = new BinaryReader(data);
            width = drawing.ReadUInt16();
            height = drawing.ReadUInt16();
            sampleRate = drawing.ReadUInt16();
            frames = new long[drawing.ReadUInt16()];
            for (int i = 0; i < frames.Length; i++)
            {
                int length = drawing.ReadUInt16();
                frames[i] = data.Position;
                data.Position += length;
            }
        }

        internal void Play(Form window)
        {
            display = Screen.FromControl(window).DeviceName;
            window.LocationChanged += delegate { display = Screen.FromControl(window).DeviceName; };
            clock.Start();
            ThreadPool.QueueUserWorkItem(delegate { RequestFrames(); });
        }

        void RequestFrames()
        {
            string current = null;
            var blank = new VerticalBlank();
            Action repaint = delegate
            {
                if (!stopped) Refresh();
                Interlocked.Exchange(ref paintQueued, 0);
            };
            try
            {
                while (!stopped)
                {
                    string target = display;
                    if (target != current)
                    {
                        CloseAdapter(blank.Adapter);
                        blank = OpenDisplay(target);
                        current = target;
                    }
                    if (blank.Adapter == 0 || D3DKMTWaitForVerticalBlankEvent(ref blank) != 0)
                        Thread.Sleep(16);

                    if (Interlocked.Exchange(ref paintQueued, 1) == 0)
                    {
                        try { BeginInvoke(repaint); }
                        catch (InvalidOperationException) { break; }
                    }
                    if (clock.Elapsed.TotalSeconds * sampleRate >= frames.Length - 1)
                        break;
                }
            }
            finally { CloseAdapter(blank.Adapter); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float scale = 0.68f * Math.Min(ClientSize.Width / (float)width, ClientSize.Height / (float)height);
            if (scale <= 0) return;
            int index = Math.Min(frames.Length - 1, (int)(clock.Elapsed.TotalSeconds * sampleRate));
            drawing.BaseStream.Position = frames[index];
            var graphics = e.Graphics;
            var state = graphics.Save();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TranslateTransform((ClientSize.Width - width * scale) / 2, (ClientSize.Height - height * scale) / 2);
            graphics.ScaleTransform(scale, scale);
            int shapeCount = drawing.ReadByte();
            for (int i = 0; i < shapeCount; i++)
            {
                int red = drawing.ReadByte(), green = drawing.ReadByte(), blue = drawing.ReadByte();
                Color color = Color.FromArgb(drawing.ReadByte(), red, green, blue);
                float strokeWidth = drawing.ReadSingle();
                int count = drawing.ReadByte();
                var points = new PointF[count];
                var types = new byte[count];
                for (int j = 0; j < count; j++)
                {
                    points[j] = new PointF(drawing.ReadSingle(), drawing.ReadSingle());
                    types[j] = drawing.ReadByte();
                }
                using (var path = new GraphicsPath(points, types, FillMode.Winding))
                {
                    if (strokeWidth > 0)
                        DrawStroke(graphics, path, color, strokeWidth, scale);
                    else
                    {
                        using (var brush = new SolidBrush(color)) graphics.FillPath(brush, path);
                    }
                }
            }
            graphics.Restore(state);
            base.OnPaint(e);
        }

        static void DrawStroke(Graphics graphics, GraphicsPath path, Color color, float width, float scale)
        {
            RectangleF bounds = path.GetBounds();
            // GDI+ can reject rounded strokes shorter than a pixel.
            if ((bounds.Width + bounds.Height) * scale < 1)
            {
                using (var brush = new SolidBrush(color))
                    graphics.FillEllipse(brush, bounds.X + (bounds.Width - width) / 2,
                        bounds.Y + (bounds.Height - width) / 2, width, width);
                return;
            }
            using (var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                graphics.DrawPath(pen, path);
        }

        protected override void Dispose(bool disposing)
        {
            stopped = true;
            if (disposing && drawing != null) drawing.Dispose();
            base.Dispose(disposing);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DisplayAdapter
        {
            public IntPtr Context;
            public uint Adapter, LuidLow, LuidHigh, Source;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct VerticalBlank
        {
            public uint Adapter, Device, Source;
        }

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateDC(string driver, string device, IntPtr port, IntPtr mode);
        [DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr context);
        [DllImport("gdi32.dll")]
        static extern int D3DKMTOpenAdapterFromHdc(ref DisplayAdapter adapter);
        [DllImport("gdi32.dll")]
        static extern int D3DKMTWaitForVerticalBlankEvent(ref VerticalBlank blank);
        [DllImport("gdi32.dll")]
        static extern int D3DKMTCloseAdapter(ref uint adapter);

        static VerticalBlank OpenDisplay(string device)
        {
            var adapter = new DisplayAdapter { Context = CreateDC(device, device, IntPtr.Zero, IntPtr.Zero) };
            if (adapter.Context == IntPtr.Zero) return new VerticalBlank();
            try
            {
                return D3DKMTOpenAdapterFromHdc(ref adapter) == 0
                    ? new VerticalBlank { Adapter = adapter.Adapter, Source = adapter.Source }
                    : new VerticalBlank();
            }
            finally { DeleteDC(adapter.Context); }
        }

        static void CloseAdapter(uint adapter)
        {
            if (adapter != 0) D3DKMTCloseAdapter(ref adapter);
        }
    }
}

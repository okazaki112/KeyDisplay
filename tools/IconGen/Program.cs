using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// GDI+ 代码绘制应用/托盘图标：暖橙圆角方 + 白色「键」。
// ICO 用经典 BMP/DIB 载荷（BITMAPINFOHEADER 双倍高 XOR+AND），不用 PNG 载荷——
// 实测 PNG-in-ICO 在 GDI DrawIcon 与托盘管线渲染成灰绿垃圾（v1.0.1 取证：center=171,171,171）。
// 用法: dotnet run --project tools/IconGen -- <输出ico路径>
string outPath = args.Length > 0 ? args[0]
    : Path.Combine("..", "..", "src", "KeyDisplay.App", "app.ico");
outPath = Path.GetFullPath(outPath);
Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);

int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
var frames = new List<(int Size, byte[] Image)>(sizes.Length);

foreach (int s in sizes)
{
    using var bmp = RenderMaster(s);
    frames.Add((s, BuildDibPayload(bmp, s)));
}

using (var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write))
using (var bw = new BinaryWriter(fs))
{
    bw.Write((short)0);
    bw.Write((short)1); // 1 = icon
    bw.Write((short)frames.Count);
    long offset = 6 + frames.Count * 16L;
    foreach (var (size, image) in frames)
    {
        bw.Write((byte)(size >= 256 ? 0 : size));
        bw.Write((byte)(size >= 256 ? 0 : size));
        bw.Write((byte)0); bw.Write((byte)0);
        bw.Write((short)1);  // planes
        bw.Write((short)32); // bpp
        bw.Write(image.Length);
        bw.Write((int)offset);
        offset += image.Length;
    }
    foreach (var (_, image) in frames)
        bw.Write(image);
}

Console.WriteLine("ICO written (BMP/DIB payloads): " + outPath + " (" + new FileInfo(outPath).Length + " bytes)");
return;

static Bitmap RenderMaster(int s)
{
    var bmp = new Bitmap(s, s, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    using var g = Graphics.FromImage(bmp);
    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

    float pad = Math.Max(1f, s * 0.06f);
    float radius = s * 0.22f;
    var rect = new RectangleF(pad, pad, s - pad * 2, s - pad * 2);

    using (var path = Rounded(rect, radius))
    using (var br = new LinearGradientBrush(new Rectangle(0, 0, s, s),
               Color.FromArgb(255, 0xFF, 0x7A, 0x2E), Color.FromArgb(255, 0xD9, 0x48, 0x04), 45f))
    {
        g.FillPath(br, path);
    }
    using (var path = Rounded(RectangleF.Inflate(rect, -s * 0.035f, -s * 0.035f), radius * 0.8f))
    using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1f, s * 0.02f)))
    {
        g.DrawPath(pen, path);
    }
    using (var font = new Font("Microsoft YaHei UI", s * 0.56f * 72f / 96f, FontStyle.Bold, GraphicsUnit.Point))
    {
        TextRenderer.DrawText(g, "键", font, new Rectangle(0, (int)(s * 0.02f), s, s),
            Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
    return bmp;
}

static GraphicsPath Rounded(RectangleF r, float rad)
{
    float d = rad * 2;
    var p = new GraphicsPath();
    p.AddArc(r.X, r.Y, d, d, 180, 90);
    p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
    p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
    p.CloseFigure();
    return p;
}

// ICONIMAGE = BITMAPINFOHEADER(40) + XOR(BGRA bottom-up) + AND(1bpp bottom-up, 行 4 字节对齐)
static byte[] BuildDibPayload(Bitmap bmp, int s)
{
    var rect = new Rectangle(0, 0, s, s);
    var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    byte[] xor = new byte[s * s * 4];
    try
    {
        // GDI 内存布局即 BGRA；ICO 要求 bottom-up 行序
        for (int y = 0; y < s; y++)
        {
            IntPtr srcRow = data.Scan0 + (s - 1 - y) * data.Stride;
            Marshal.Copy(srcRow, xor, y * s * 4, s * 4);
        }
    }
    finally
    {
        bmp.UnlockBits(data);
    }

    int maskStride = ((s + 31) / 32) * 4;
    byte[] and = new byte[maskStride * s];
    for (int y = 0; y < s; y++)          // bottom-up 行序与 XOR 一致
    {
        int srcY = s - 1 - y;
        for (int x = 0; x < s; x++)
        {
            byte a = xor[(srcY * s + x) * 4 + 3]; // alpha
            if (a < 128)                            // 透明 → 掩码位 1
                and[y * maskStride + (x / 8)] |= (byte)(0x80 >> (x % 8));
        }
    }

    using var ms = new MemoryStream();
    using (var bw = new BinaryWriter(ms))
    {
        bw.Write(40);            // biSize
        bw.Write(s);             // biWidth
        bw.Write(s * 2);         // biHeight（XOR+AND 双倍高，ICO 规范）
        bw.Write((short)1);      // biPlanes
        bw.Write((short)32);     // biBitCount
        bw.Write(0);             // biCompression = BI_RGB
        bw.Write(xor.Length + and.Length); // biSizeImage
        bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
        bw.Write(xor);
        bw.Write(and);
    }
    return ms.ToArray();
}

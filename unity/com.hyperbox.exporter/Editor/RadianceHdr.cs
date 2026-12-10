using System;
using System.IO;
using System.Text;

namespace HyperBox.Export
{
    /// <summary>
    /// Writes (and reads back) Radiance .hdr images: RGBE pixels with run-length encoded scanlines,
    /// the format three.js's HDRLoader and Godot open as HDR. Used for the captured skybox so a sun
    /// brighter than white stays bright, and HyperBox can light the scene from the sky. Pure C#.
    /// </summary>
    public static class RadianceHdr
    {
        /// <summary>`rgb`: width × height × 3 linear floats, top row first.</summary>
        public static byte[] Write(float[] rgb, int width, int height)
        {
            if (rgb.Length < width * height * 3) throw new ArgumentException("not enough pixels");
            var ms = new MemoryStream();
            var header = Encoding.ASCII.GetBytes($"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y {height} +X {width}\n");
            ms.Write(header, 0, header.Length);
            var rle = width >= 8 && width <= 0x7fff;
            var line = new byte[width * 4];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var o = (y * width + x) * 3;
                    Rgbe(rgb[o], rgb[o + 1], rgb[o + 2], line, x * 4);
                }
                if (!rle) { ms.Write(line, 0, line.Length); continue; }
                ms.WriteByte(2); ms.WriteByte(2); ms.WriteByte((byte)(width >> 8)); ms.WriteByte((byte)(width & 0xff));
                for (var c = 0; c < 4; c++) WriteChannel(ms, line, c, width);
            }
            return ms.ToArray();
        }

        static void Rgbe(float r, float g, float b, byte[] dst, int o)
        {
            r = Clean(r); g = Clean(g); b = Clean(b);
            var v = Math.Max(r, Math.Max(g, b));
            if (v < 1e-32f) { dst[o] = dst[o + 1] = dst[o + 2] = dst[o + 3] = 0; return; }
            var e = (int)Math.Ceiling(Math.Log(v, 2) + 1e-9);
            var scale = Math.Pow(2, -e) * 256;
            // Rounding can carry a channel up to 256: step the exponent once more.
            if (v * scale >= 255.5) { e++; scale *= 0.5; }
            dst[o] = (byte)Math.Min(255, Math.Round(r * scale));
            dst[o + 1] = (byte)Math.Min(255, Math.Round(g * scale));
            dst[o + 2] = (byte)Math.Min(255, Math.Round(b * scale));
            dst[o + 3] = (byte)Math.Max(0, Math.Min(255, e + 128));
        }

        static float Clean(float v) => float.IsNaN(v) || v < 0 ? 0 : float.IsInfinity(v) ? 65504f : v;

        /// <summary>One channel of a scanline: runs of 3+ equal bytes as (128 + n, value), the rest as
        /// literal spans (n, bytes…), n ≤ 127 / 128.</summary>
        static void WriteChannel(Stream s, byte[] line, int c, int width)
        {
            var x = 0;
            while (x < width)
            {
                // Find the next run of at least 3.
                var runStart = x; var runLen = 0;
                while (runStart < width)
                {
                    runLen = 1;
                    while (runStart + runLen < width && runLen < 127 && line[(runStart + runLen) * 4 + c] == line[runStart * 4 + c]) runLen++;
                    if (runLen >= 3) break;
                    runStart += runLen;
                }
                if (runLen < 3) runStart = width;
                // Literals before it.
                while (x < runStart)
                {
                    var n = Math.Min(128, runStart - x);
                    s.WriteByte((byte)n);
                    for (var i = 0; i < n; i++) s.WriteByte(line[(x + i) * 4 + c]);
                    x += n;
                }
                if (runStart < width)
                {
                    s.WriteByte((byte)(128 + runLen));
                    s.WriteByte(line[runStart * 4 + c]);
                    x = runStart + runLen;
                }
            }
        }

        /// <summary>Reads an .hdr written by Write (or any RLE / flat RGBE file with a -Y h +X w
        /// layout). Returns top-row-first linear floats.</summary>
        public static float[] Read(byte[] data, out int width, out int height)
        {
            var p = 0;
            string Line()
            {
                var sb = new StringBuilder();
                while (p < data.Length && data[p] != '\n') sb.Append((char)data[p++]);
                p++;
                return sb.ToString();
            }
            if (!Line().StartsWith("#?")) throw new InvalidDataException("not a Radiance file");
            string l;
            while ((l = Line()).Length > 0) { }
            var dims = Line().Split(' ');
            if (dims.Length != 4 || dims[0] != "-Y" || dims[2] != "+X") throw new InvalidDataException("unsupported layout");
            height = int.Parse(dims[1]); width = int.Parse(dims[3]);
            var outp = new float[width * height * 3];
            var line = new byte[width * 4];
            for (var y = 0; y < height; y++)
            {
                if (width >= 8 && width <= 0x7fff && data[p] == 2 && data[p + 1] == 2 && (data[p + 2] & 0x80) == 0)
                {
                    p += 4;
                    for (var c = 0; c < 4; c++)
                    {
                        var x = 0;
                        while (x < width)
                        {
                            int n = data[p++];
                            if (n > 128) { n -= 128; var v = data[p++]; for (var i = 0; i < n; i++) line[(x++) * 4 + c] = v; }
                            else for (var i = 0; i < n; i++) line[(x++) * 4 + c] = data[p++];
                        }
                    }
                }
                else
                {
                    Array.Copy(data, p, line, 0, width * 4);
                    p += width * 4;
                }
                for (var x = 0; x < width; x++)
                {
                    var e = line[x * 4 + 3];
                    var f = e == 0 ? 0 : Math.Pow(2, e - 136);
                    for (var c = 0; c < 3; c++) outp[(y * width + x) * 3 + c] = (float)(line[x * 4 + c] * f);  // as three.js decodes it
                }
            }
            return outp;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace RightDock.Services
{
    /// <summary>
    /// Reads text out of a picture with the text reader that is part of Windows. Nothing leaves
    /// the computer, and it reads every language that has the reader installed in Windows.
    /// </summary>
    internal static class ScreenTextReader
    {
        private const int Margin = 24;

        internal static bool IsAvailable
        {
            get
            {
                try
                {
                    return OcrEngine.AvailableRecognizerLanguages.Count > 0;
                }
                catch (Exception ex)
                {
                    Log.Error("The Windows text reader is not available.", ex);
                    return false;
                }
            }
        }

        /// <summary>The text in the picture, one line per line; empty when there is none.</summary>
        internal static async Task<string> ReadAsync(Bitmap picture)
        {
            OcrEngine engine = OcrEngine.TryCreateFromUserProfileLanguages()
                ?? OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages.First());

            using (Bitmap prepared = Prepare(picture, (int)OcrEngine.MaxImageDimension))
            using (SoftwareBitmap bitmap = ToSoftwareBitmap(prepared))
            {
                OcrResult result = await engine.RecognizeAsync(bitmap);
                return Join(result.Lines.Select(line => line.Text));
            }
        }

        internal static string Join(IEnumerable<string> lines)
        {
            return string.Join(Environment.NewLine,
                lines.Select(CloseGaps).Where(line => line.Length > 0));
        }

        /// <summary>The reader puts a space after every word, which is wrong for Chinese and Japanese.</summary>
        private static string CloseGaps(string line)
        {
            string text = (line ?? string.Empty).Trim();
            var result = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == ' ' && i > 0 && i + 1 < text.Length && IsUnspaced(text[i - 1]) && IsUnspaced(text[i + 1])) continue;
                result.Append(text[i]);
            }

            return result.ToString();
        }

        private static bool IsUnspaced(char letter)
        {
            return letter >= '\u3000' && letter <= '\u30FF'
                || letter >= '\u3400' && letter <= '\u9FFF'
                || letter >= '\uFF00' && letter <= '\uFFEF';
        }

        /// <summary>
        /// Small screen text reads much better enlarged, and text that touches the edge of the
        /// picture gets lost, so the picture grows and gets a margin in its own background colour.
        /// </summary>
        internal static Bitmap Prepare(Bitmap picture, int maximum)
        {
            double zoom = picture.Height < 80 ? 3 : picture.Height < 700 ? 2 : 1;
            int longest = Math.Max(picture.Width, picture.Height);
            zoom = Math.Min(zoom, (maximum - 2.0 * Margin) / longest);

            int width = Math.Max(1, (int)(picture.Width * zoom));
            int height = Math.Max(1, (int)(picture.Height * zoom));
            var prepared = new Bitmap(width + 2 * Margin, height + 2 * Margin, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(prepared))
            using (var edges = new ImageAttributes())
            {
                edges.SetWrapMode(WrapMode.TileFlipXY);
                graphics.Clear(Color.FromArgb(255, picture.GetPixel(0, 0)));
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(picture, new Rectangle(Margin, Margin, width, height),
                    0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel, edges);
            }

            return prepared;
        }

        private static SoftwareBitmap ToSoftwareBitmap(Bitmap picture)
        {
            BitmapData data = picture.LockBits(new Rectangle(0, 0, picture.Width, picture.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var pixels = new byte[picture.Width * 4 * picture.Height];
                for (int row = 0; row < picture.Height; row++)
                {
                    Marshal.Copy(data.Scan0 + row * data.Stride, pixels, row * picture.Width * 4, picture.Width * 4);
                }

                return SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8,
                    picture.Width, picture.Height, BitmapAlphaMode.Ignore);
            }
            finally
            {
                picture.UnlockBits(data);
            }
        }
    }
}

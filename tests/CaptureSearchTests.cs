using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Windows.Media.Ocr;

namespace Pegline
{
    static class CaptureSearchTests
    {
        public static void Run()
        {
            Check(CaptureSearch.Matches("A searchable note", "SEARCHABLE"), "Case-insensitive text search");
            Check(!CaptureSearch.Matches(null, "missing"), "Missing file text does not match");
            Check(Notes.WebLink(" https://example.com/docs ") != null, "Standalone web links are recognized");
            Check(Notes.WebLink("https://example.com/ more words") == null, "Full notes are not classified as links");
            Check(Notes.WebLink("file:///C:/Windows") == null, "File URLs cannot launch via the link handler");

            var data = new DataObject();
            data.SetText("Example text");
            Check(!ClipboardCatcher.IsPrivate(data), "Ordinary clipboard content stays eligible");
            data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
            Check(ClipboardCatcher.IsPrivate(data), "Windows clipboard history opt-out is honored");
            var marked = new DataObject();
            marked.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[1]));
            Check(ClipboardCatcher.IsPrivate(marked), "Windows clipboard monitor exclusion is honored");

            string path = Path.Combine(Path.GetTempPath(), "Pegline-ocr-" + Guid.NewGuid() + ".png");
            try
            {
                if (OcrEngine.AvailableRecognizerLanguages.Count == 0)
                {
                    Console.WriteLine("SKIP native OCR fixture (no recognition language installed).");
                    return;
                }
                using (var bitmap = new Bitmap(1000, 180))
                using (var graphics = Graphics.FromImage(bitmap))
                using (var font = new Font("Arial", 54, System.Drawing.FontStyle.Bold))
                {
                    graphics.Clear(Color.White);
                    graphics.DrawString("DESKTOP SAMPLE", font, Brushes.Black, new PointF(35, 38));
                    bitmap.Save(path, ImageFormat.Png);
                }
                var task = Task.Run(() => CaptureSearch.Recognize(path));
                Check(task.Wait(TimeSpan.FromSeconds(15)), "Windows native OCR completes");
                Check(CaptureSearch.Matches(task.Result, "desktop sample"), "Words in a real PNG are searchable via Windows OCR");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
            Console.WriteLine("PASS " + message);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;

namespace Pegline
{
    static class CaptureSearch
    {
        public static bool Matches(string value, string query)
        {
            return !string.IsNullOrEmpty(value) &&
                value.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        public static async Task<string> Recognize(string path)
        {
            try
            {
                var engine = OcrEngine.TryCreateFromUserProfileLanguages();
                if (engine == null) return "";
                var file = await AsTask(StorageFile.GetFileFromPathAsync(path));
                using (var stream = await AsTask(file.OpenAsync(FileAccessMode.Read)))
                {
                    var decoder = await AsTask(BitmapDecoder.CreateAsync(stream));
                    var transform = new BitmapTransform();
                    uint longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
                    if (longest > OcrEngine.MaxImageDimension)
                    {
                        double ratio = (double)OcrEngine.MaxImageDimension / longest;
                        transform.ScaledWidth = (uint)Math.Max(1, decoder.PixelWidth * ratio);
                        transform.ScaledHeight = (uint)Math.Max(1, decoder.PixelHeight * ratio);
                    }
                    using (var bitmap = await AsTask(decoder.GetSoftwareBitmapAsync(
                        BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform,
                        ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage)))
                    {
                        return (await AsTask(engine.RecognizeAsync(bitmap))).Text;
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.Write("OCR unavailable for this image: " + ex.GetType().Name);
                return "";
            }
        }

        internal static Task<T> AsTask<T>(IAsyncOperation<T> operation)
        {
            var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.Completed = (finished, status) =>
            {
                try { result.TrySetResult(finished.GetResults()); }
                catch (Exception error) { result.TrySetException(error); }
            };
            return result.Task;
        }
    }

    sealed class SearchWindow : Window
    {
        readonly Line line;
        readonly Action<HashSet<Guid>> filter;
        readonly TextBox query;
        readonly TextBlock status;
        readonly Dictionary<Guid, Entry> index;
        List<Pegged> results = new List<Pegged>();
        int revision;
        bool closed;
        bool reading;

        internal sealed class Entry
        {
            public string Path;
            public DateTime Modified;
            public Task<string> Text;
        }

        public SearchWindow(Line line, Dictionary<Guid, Entry> index, Action<HashSet<Guid>> filter)
        {
            this.line = line;
            this.index = index;
            this.filter = filter;
            Title = Loc.L("Search the line", "Buscar en el tendedero", "搜索晾衣绳");
            Width = 372;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;

            var body = new StackPanel { Margin = new Thickness(14) };
            query = new TextBox { MinHeight = 28, Padding = new Thickness(6, 3, 6, 3), FontSize = 14 };
            System.Windows.Automation.AutomationProperties.SetName(query, Title);
            body.Children.Add(query);
            status = new TextBlock { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
            body.Children.Add(status);
            Content = body;
            query.TextChanged += (sender, args) => Refresh();
            PreviewKeyDown += OnKey;
            Loaded += (sender, args) => { query.Focus(); Refresh(); };
            Closed += (sender, args) =>
            {
                closed = true;
                filter(null);
            };
        }

        public void FocusQuery()
        {
            Activate();
            query.Focus();
            query.SelectAll();
        }

        public async void Refresh()
        {
            int version = ++revision;
            string term = query.Text.Trim();
            var items = line.Items.Where(item => !item.Falling && !item.Held).Reverse().ToArray();
            if (term.Length == 0)
            {
                reading = false;
                results = items.ToList();
                filter(null);
                status.Text = Loc.L("Search screenshots, notes, and links.", "Busca capturas, notas y enlaces.", "搜索截图、便签和链接。");
                return;
            }

            var matches = new HashSet<Guid>();
            var pending = new List<KeyValuePair<Guid, Task<string>>>();
            foreach (var item in items)
            {
                if (item.IsNote)
                {
                    if (CaptureSearch.Matches(Notes.Read(item.Path), term)) matches.Add(item.Id);
                }
                else if (CaptureSearch.Matches(System.IO.Path.GetFileNameWithoutExtension(item.Path), term))
                    matches.Add(item.Id);
                else if (!item.IsVideo)
                    pending.Add(new KeyValuePair<Guid, Task<string>>(item.Id, TextFor(item)));
            }
            Apply(items, matches, pending.Any(entry => !entry.Value.IsCompleted));
            foreach (var entry in pending)
            {
                string text = await entry.Value;
                if (closed || version != revision) return;
                if (CaptureSearch.Matches(text, term)) matches.Add(entry.Key);
            }
            if (!closed && version == revision) Apply(items, matches, false);
        }

        Task<string> TextFor(Pegged item)
        {
            Entry entry;
            if (!index.TryGetValue(item.Id, out entry) || entry.Path != item.Path || entry.Modified != item.LastWrite)
            {
                string path = item.Path;
                entry = new Entry
                {
                    Path = path,
                    Modified = item.LastWrite,
                    Text = Task.Run(() => CaptureSearch.Recognize(path))
                };
                index[item.Id] = entry;
            }
            return entry.Text;
        }

        void Apply(Pegged[] items, HashSet<Guid> matches, bool pending)
        {
            reading = pending;
            results = items.Where(item => matches.Contains(item.Id)).ToList();
            filter(matches);
            status.Text = pending ? Loc.L("Reading screenshot text…", "Leyendo las capturas…", "正在识别截图文字…")
                : results.Count == 0 ? Loc.L("No matches", "Sin resultados", "无匹配结果")
                : string.Format(Loc.L("Matches: {0} · Enter copies the newest", "Resultados: {0} · Intro copia el más reciente",
                    "匹配数：{0} · 回车复制最新结果"), results.Count);
        }

        void OnKey(object sender, KeyEventArgs args)
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                Close();
            }
            else if (args.Key == Key.Enter && !reading && results.Count != 0)
            {
                args.Handled = true;
                line.Copy(results[0].Id);
                Close();
            }
        }
    }
}

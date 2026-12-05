using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Media.Editing;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Streams;

namespace Pegline
{
    static class VideoFiles
    {
        public static bool Accepts(string path)
        {
            string extension = Path.GetExtension(path);
            return string.Equals(extension, ".mp4", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".mov", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".m4v", StringComparison.OrdinalIgnoreCase);
        }

        public static BitmapSource Placeholder()
        {
            var bitmap = BitmapSource.Create(320, 180, 96, 96, PixelFormats.Gray8, null,
                new byte[320 * 180], 320);
            bitmap.Freeze();
            return bitmap;
        }

        public static async Task<BitmapSource> Poster(string path)
        {
            try
            {
                var file = await CaptureSearch.AsTask(StorageFile.GetFileFromPathAsync(path)).ConfigureAwait(false);
                using (var thumbnail = await CaptureSearch.AsTask(file.GetThumbnailAsync(ThumbnailMode.SingleItem, 480)).ConfigureAwait(false))
                {
                    if (thumbnail == null || thumbnail.Type != ThumbnailType.Image || thumbnail.Size == 0 || thumbnail.Size > 8 * 1024 * 1024)
                        return null;
                    using (var stream = thumbnail.GetInputStreamAt(0))
                    using (var reader = new DataReader(stream))
                    {
                        var count = await CaptureSearch.AsTask(reader.LoadAsync((uint)thumbnail.Size)).ConfigureAwait(false);
                        byte[] bytes = new byte[count];
                        reader.ReadBytes(bytes);
                        using (var image = new MemoryStream(bytes, false))
                        {
                            var frame = BitmapFrame.Create(image, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                            frame.Freeze();
                            return frame;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.Write("Recording thumbnail unavailable: " + ex.GetType().Name);
                return null;
            }
        }

        internal static async Task Render(MediaComposition composition, string path, CancellationToken token)
        {
            var file = await CaptureSearch.AsTask(StorageFile.GetFileFromPathAsync(path)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var operation = composition.RenderToFileAsync(file, MediaTrimmingPreference.Precise);
            var result = new TaskCompletionSource<TranscodeFailureReason>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(operation.Cancel))
            {
                operation.Completed = (finished, status) =>
                {
                    if (status == AsyncStatus.Canceled) { result.TrySetCanceled(); return; }
                    try { result.TrySetResult(finished.GetResults()); }
                    catch (Exception error) { result.TrySetException(error); }
                };
                if (await result.Task.ConfigureAwait(false) != TranscodeFailureReason.None)
                    throw new IOException("Windows could not encode the selected recording.");
            }
        }

        public static async Task Trim(string input, string output, TimeSpan start, TimeSpan end, CancellationToken token)
        {
            if (File.Exists(output)) throw new IOException("The destination already exists.");
            var file = await CaptureSearch.AsTask(StorageFile.GetFileFromPathAsync(input)).ConfigureAwait(false);
            var clip = await CaptureSearch.AsTask(MediaClip.CreateFromFileAsync(file)).ConfigureAwait(false);
            end = end > clip.OriginalDuration ? clip.OriginalDuration : end;
            if (start < TimeSpan.Zero || end - start < TimeSpan.FromMilliseconds(50))
                throw new ArgumentOutOfRangeException("start", "Choose a range of at least 0.05 seconds.");
            clip.TrimTimeFromStart = start;
            clip.TrimTimeFromEnd = clip.OriginalDuration - end;
            var composition = new MediaComposition();
            composition.Clips.Add(clip);

            string staging = Path.Combine(Path.GetDirectoryName(output), "Pegline-" + Guid.NewGuid().ToString("N") + ".mp4");
            try
            {
                using (new FileStream(staging, FileMode.CreateNew, System.IO.FileAccess.Write)) { }
                await Render(composition, staging, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (new FileInfo(staging).Length == 0) throw new IOException("The trimmed recording was empty.");
                File.Move(staging, output);
            }
            finally
            {
                try { File.Delete(staging); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    sealed class VideoWindow : Window
    {
        readonly string filePath;
        readonly Action<string> exported;
        readonly MediaElement player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Stretch = Stretch.Uniform };
        readonly Slider position = new Slider { IsEnabled = false, IsMoveToPointEnabled = true, SmallChange = 0.25, LargeChange = 2 };
        readonly Slider start = new Slider { IsMoveToPointEnabled = true, SmallChange = 0.1, LargeChange = 1 };
        readonly Slider end = new Slider { IsMoveToPointEnabled = true, SmallChange = 0.1, LargeChange = 1 };
        readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        readonly TextBlock time = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        readonly Button toggle, save;
        readonly StackPanel trim = new StackPanel();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        CancellationTokenSource saving;
        bool playing, loaded, updatePosition, previewRange, closed;

        public VideoWindow(string filePath, Action<string> exported, bool showTrim, bool held = false)
        {
            this.filePath = filePath;
            this.exported = exported;
            Title = Path.GetFileName(filePath);
            Width = held ? 470 : 720;
            Height = held ? 375 : 570;
            MinWidth = 340;
            MinHeight = 310;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = !held;
            Topmost = held;

            var body = new DockPanel { Margin = new Thickness(12) };
            var controls = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(controls, Dock.Bottom);
            body.Children.Add(controls);
            body.Children.Add(new Border { Background = Brushes.Black, Child = player });
            Content = body;
            controls.Children.Add(position);
            AutomationProperties.SetName(position, Loc.L("Playback position", "Posición de reproducción", "播放进度"));
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 8) };
            controls.Children.Add(actions);
            toggle = Button(actions, Loc.L("Play", "Reproducir", "播放"), () => Toggle(false));
            toggle.IsEnabled = false;
            Button(actions, Loc.L("Trim", "Recortar", "裁剪"), () => trim.Visibility =
                trim.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible);
            if (held) Button(actions, Loc.L("Return to line", "Volver al tendedero", "挂回绳上"), Close);
            actions.Children.Add(time);
            controls.Children.Add(trim);
            TrimSlider(trim, start, Loc.L("Start", "Inicio", "开始"));
            TrimSlider(trim, end, Loc.L("End", "Fin", "结束"));
            var trimActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            trim.Children.Add(trimActions);
            Button(trimActions, Loc.L("Play selection", "Reproducir selección", "播放选段"), () => Toggle(true));
            save = Button(trimActions, Loc.L("Save trimmed copy…", "Guardar copia recortada…", "保存裁剪副本…"), SaveCopy);
            trim.Visibility = showTrim ? Visibility.Visible : Visibility.Collapsed;
            trim.IsEnabled = false;
            controls.Children.Add(status);
            status.Text = Loc.L("Opening recording…", "Abriendo grabación…", "正在打开录屏…");

            player.MediaOpened += delegate { SetDuration(); };
            player.MediaEnded += delegate { StopPlayback(); };
            player.MediaFailed += (sender, args) =>
            {
                loaded = false;
                StopPlayback();
                toggle.IsEnabled = position.IsEnabled = trim.IsEnabled = false;
                status.Text = Loc.L("Windows could not play this recording. Check that its codec is installed.",
                    "Windows no pudo reproducir esta grabación. Comprueba el códec.", "Windows 无法播放此录屏，请检查编解码器。");
            };
            position.ValueChanged += delegate
            {
                if (loaded && !updatePosition) player.Position = TimeSpan.FromSeconds(position.Value);
                UpdateTime();
            };
            start.ValueChanged += delegate { BoundsChanged(true); };
            end.ValueChanged += delegate { BoundsChanged(false); };
            timer.Tick += delegate
            {
                SetPosition(player.Position.TotalSeconds);
                if (previewRange && player.Position.TotalSeconds >= end.Value) StopPlayback();
            };
            Loaded += delegate { player.Source = new Uri(filePath); player.Play(); };
            Closed += delegate
            {
                closed = true;
                if (saving != null) saving.Cancel();
                timer.Stop();
                player.Close();
            };
            PreviewKeyDown += (sender, args) =>
            {
                if (args.Key == Key.Escape) { args.Handled = true; Close(); }
            };
        }

        internal static Button Button(Panel parent, string title, Action run)
        {
            var button = new Button { Content = title, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 6, 0) };
            button.Click += delegate { run(); };
            parent.Children.Add(button);
            return button;
        }

        void TrimSlider(Panel parent, Slider input, string label)
        {
            var row = new DockPanel();
            var text = new TextBlock { Width = 110, Text = label, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(input, label);
            Action update = delegate { text.Text = label + "  " + Format(input.Value); };
            input.ValueChanged += delegate { update(); };
            update();
            row.Children.Add(text);
            row.Children.Add(input);
            parent.Children.Add(row);
        }

        void SetDuration()
        {
            player.Pause();
            if (!player.NaturalDuration.HasTimeSpan)
            {
                status.Text = Loc.L("The recording duration is unavailable.", "No se pudo leer la duración.", "无法读取录屏时长。");
                return;
            }
            position.Maximum = start.Maximum = end.Maximum = player.NaturalDuration.TimeSpan.TotalSeconds;
            end.Value = end.Maximum;
            loaded = true;
            position.IsEnabled = toggle.IsEnabled = trim.IsEnabled = true;
            status.Text = "";
            UpdateTime();
        }

        void BoundsChanged(bool fromStart)
        {
            if (!loaded || updatePosition) return;
            StopPlayback();
            updatePosition = true;
            double gap = Math.Min(0.1, end.Maximum);
            if (fromStart) start.Value = Math.Min(start.Value, Math.Max(0, end.Value - gap));
            else end.Value = Math.Max(end.Value, Math.Min(end.Maximum, start.Value + gap));
            double point = fromStart ? start.Value : end.Value;
            player.Position = TimeSpan.FromSeconds(point);
            position.Value = point;
            updatePosition = false;
        }

        void SetPosition(double point)
        {
            updatePosition = true;
            position.Value = point;
            updatePosition = false;
        }

        void Toggle(bool range)
        {
            if (!loaded) return;
            if (playing && (!range || previewRange)) { StopPlayback(); return; }
            previewRange = range;
            double point = position.Value;
            if (range) point = start.Value;
            else if (point >= position.Maximum - 0.05) point = 0;
            player.Position = TimeSpan.FromSeconds(point);
            player.Play();
            playing = true;
            toggle.Content = Loc.L("Pause", "Pausa", "暂停");
            timer.Start();
        }

        void StopPlayback()
        {
            player.Pause();
            timer.Stop();
            playing = false;
            toggle.Content = Loc.L("Play", "Reproducir", "播放");
        }

        void UpdateTime() { time.Text = Format(position.Value) + " / " + Format(position.Maximum); }

        static string Format(double seconds)
        {
            var time = TimeSpan.FromSeconds(seconds);
            return time.TotalHours >= 1 ? string.Format("{0}:{1:00}:{2:00}", (int)time.TotalHours, time.Minutes, time.Seconds)
                : string.Format("{0}:{1:00}.{2}", time.Minutes, time.Seconds, time.Milliseconds / 100);
        }

        async void SaveCopy()
        {
            if (saving != null || !loaded) return;
            var dialog = new SaveFileDialog
            {
                FileName = Path.GetFileNameWithoutExtension(filePath) + " - trimmed",
                DefaultExt = ".mp4",
                AddExtension = true,
                OverwritePrompt = false,
                Filter = "MP4 (*.mp4)|*.mp4",
                InitialDirectory = Path.GetDirectoryName(filePath)
            };
            if (dialog.ShowDialog(this) != true) return;
            if (!string.Equals(Path.GetExtension(dialog.FileName), ".mp4", StringComparison.OrdinalIgnoreCase))
            {
                status.Text = Loc.L("Use an .mp4 file name for the copy.", "Usa un nombre con extensión .mp4.", "请使用 .mp4 文件名。");
                return;
            }
            if (File.Exists(dialog.FileName))
            {
                status.Text = Loc.L("Choose a new file name for the copy.", "Elige un nombre nuevo para la copia.", "请为副本选择新的文件名。");
                return;
            }
            StopPlayback();
            saving = new CancellationTokenSource();
            save.IsEnabled = false;
            status.Text = Loc.L("Saving trimmed recording…", "Guardando grabación recortada…", "正在保存裁剪后的录屏…");
            try
            {
                await VideoFiles.Trim(filePath, dialog.FileName, TimeSpan.FromSeconds(start.Value),
                    TimeSpan.FromSeconds(end.Value), saving.Token);
                if (closed) return;
                status.Text = Loc.L("Trimmed copy saved.", "Copia recortada guardada.", "已保存裁剪副本。");
                exported(dialog.FileName);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Trace.Write("Trim failed: " + ex);
                if (!closed) status.Text = Loc.L("Could not save the trim. Check the codec, range, and destination.",
                    "No se pudo guardar el recorte. Comprueba el códec, el intervalo y el destino.", "无法保存裁剪，请检查编解码器、选段和保存位置。");
            }
            finally
            {
                saving.Dispose();
                saving = null;
                if (!closed) save.IsEnabled = true;
            }
        }
    }
}

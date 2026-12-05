using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Windows.Media.Editing;
using Windows.Storage;

namespace Pegline
{
    static class FeatureTests
    {
        public static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "Pegline-features-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                TestVideo(root);
                TestLine(root);
            }
            finally
            {
                try { Directory.Delete(root, true); }
                catch (IOException) { }
            }
        }

        static void TestVideo(string root)
        {
            string input = Path.Combine(root, "fixture.mp4");
            string output = Path.Combine(root, "trim.mp4");
            using (File.Create(input)) { }
            var generate = Task.Run(async () =>
            {
                var clip = MediaClip.CreateFromColor(Windows.UI.Colors.SeaGreen, TimeSpan.FromSeconds(3));
                var composition = new MediaComposition();
                composition.Clips.Add(clip);
                await VideoFiles.Render(composition, input, CancellationToken.None);
            });
            Wait(generate);
            Check(new FileInfo(input).Length > 0, "Generated playable Windows recording fixture");

            string watched = null;
            var watcher = new CaptureFolderWatcher(root, path => watched = path, () => { }, VideoFiles.Accepts);
            watcher.Start();
            try
            {
                string incoming = Path.Combine(root, "new-capture.mp4");
                File.Copy(input, incoming);
                Until(() => watched == incoming);
                Check(watched == incoming, "Recording watcher reports a newly saved MP4");
            }
            finally { watcher.Stop(); }

            var trim = Task.Run(() => VideoFiles.Trim(input, output, TimeSpan.FromSeconds(0.5),
                TimeSpan.FromSeconds(2), CancellationToken.None));
            Wait(trim);
            var durations = Task.Run(async () =>
            {
                var original = await CaptureSearch.AsTask(StorageFile.GetFileFromPathAsync(input));
                var copy = await CaptureSearch.AsTask(StorageFile.GetFileFromPathAsync(output));
                var originalClip = await CaptureSearch.AsTask(MediaClip.CreateFromFileAsync(original));
                var trimmedClip = await CaptureSearch.AsTask(MediaClip.CreateFromFileAsync(copy));
                return new[] { originalClip.OriginalDuration.TotalSeconds, trimmedClip.OriginalDuration.TotalSeconds };
            });
            Wait(durations);
            Check(Math.Abs(durations.Result[0] - 3) < 0.12 && Math.Abs(durations.Result[1] - 1.5) < 0.12,
                "MP4 trimming produces the requested duration and preserves the original");
            Check(!Directory.EnumerateFiles(root, "Pegline-*.mp4").Any(), "Trim staging file is cleaned up");
            var exported = File.ReadAllBytes(output);
            try
            {
                VideoFiles.Trim(input, output, TimeSpan.Zero, TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult();
                throw new Exception("Trimming overwrote an existing copy.");
            }
            catch (IOException)
            {
                Check(exported.SequenceEqual(File.ReadAllBytes(output)), "A trimmed copy never overwrites an existing file");
            }

            var player = new VideoWindow(input, path => { }, true);
            try
            {
                player.Show();
                var field = typeof(VideoWindow).GetField("loaded", BindingFlags.NonPublic | BindingFlags.Instance);
                Until(() => (bool)field.GetValue(player));
                Check((bool)field.GetValue(player), "Windows player loads the generated MP4");
                var toggle = typeof(VideoWindow).GetMethod("Toggle", BindingFlags.NonPublic | BindingFlags.Instance);
                var media = (MediaElement)typeof(VideoWindow).GetField("player", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(player);
                toggle.Invoke(player, new object[] { false });
                Until(() => media.Position.TotalMilliseconds > 100);
                Check(media.Position.TotalMilliseconds > 100, "Video playback advances on the Windows desktop");
            }
            finally { player.Close(); }
        }

        static void TestLine(string root)
        {
            Set(typeof(Settings), "Dir", root);
            Set(typeof(Settings), "file", Path.Combine(root, "settings.ini"));
            Set(typeof(Settings), "peggedFile", Path.Combine(root, "pegged.txt"));
            Set(typeof(Notes), "Folder", Path.Combine(root, "Notes"));
            var line = new Line { SoundOn = false };
            var panel = new LineWindow(line);
            try
            {
                panel.PlaceOnScreen();
                panel.Show();
                line.Changed += panel.Sync;
                string firstPath = Notes.Create("First sample note");
                string secondPath = Notes.Create("Second sample note");
                var first = line.Hang(firstPath, true);
                var second = line.Hang(secondPath, true);
                var recording = line.Hang(Path.Combine(root, "fixture.mp4"), true);
                line.ToggleSelection(first);
                line.ToggleSelection(second);
                var selected = line.SelectedItems(first);
                Check(selected.Length == 2 && line.SelectedItems(recording).Single().Id == recording,
                    "Selecting two cards groups their actions and preserves plain-card actions");
                var files = Line.FileTransfer(selected).GetFileDropList();
                var data = Line.BatchClipboard(selected);
                Check(files.Count == 2 && files[0] == firstPath && files[1] == secondPath,
                    "A batch drag advertises both files in one Windows transfer");
                Check(data.GetFileDropList().Count == 2 && data.GetText().Contains("First sample note") &&
                    data.GetText().Contains("Second sample note"), "Batch copy offers both files and both notes");
                var escape = new KeyEventArgs(Keyboard.PrimaryDevice, System.Windows.Interop.HwndSource.FromHwnd(panel.Handle), 0, Key.Escape)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                panel.RaiseEvent(escape);
                Check(escape.Handled && !line.HasSelection, "Escape clears the active batch through the Windows overlay");

                line.Hold(first);
                Check(line.Find(first).Held && !panel.CardFrame(first).HasValue, "Holding a note takes it off the line");
                var floating = Application.Current.Windows.OfType<HeldCardWindow>().Single();
                var text = ((DockPanel)floating.Content).Children.OfType<TextBox>().Single();
                Check(floating.IsVisible && floating.Topmost && text.IsReadOnly && text.Text == "First sample note",
                    "Floating note is visible, always on top, and has selectable text");
                floating.Close();
                Check(!line.Find(first).Held && panel.CardFrame(first).HasValue, "Closing a floating card returns it to the line");

                var external1 = Path.Combine(root, "external1.mp4");
                var external2 = Path.Combine(root, "external2.mp4");
                File.Copy(Path.Combine(root, "fixture.mp4"), external1);
                File.Copy(Path.Combine(root, "fixture.mp4"), external2);
                var firstVideo = line.Hang(external1, true);
                var secondVideo = line.Hang(external2, true);
                line.ToggleSelection(firstVideo);
                line.ToggleSelection(secondVideo);
                line.DiscardSelection();
                Check(!line.HasSelection && line.Find(firstVideo).Falling && line.Find(secondVideo).Falling &&
                    File.Exists(external1) && File.Exists(external2), "Batch take-down removes both cards and preserves external originals");
            }
            finally { panel.Close(); }
        }

        static void Set(Type type, string name, string value)
        {
            var field = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            field.GetValue(null);
            field.SetValue(null, value);
        }

        static void Wait(Task task)
        {
            if (!task.Wait(TimeSpan.FromSeconds(40))) throw new TimeoutException("Windows media task timed out.");
        }

        static void Until(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(12);
            while (!condition() && DateTime.UtcNow < deadline)
            {
                var frame = new DispatcherFrame();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
                timer.Start();
                Dispatcher.PushFrame(frame);
            }
            if (!condition()) throw new TimeoutException("Windows desktop event did not arrive.");
        }

        static void Check(bool success, string description)
        {
            if (!success) throw new Exception(description);
            Console.WriteLine("PASS " + description);
        }
    }
}

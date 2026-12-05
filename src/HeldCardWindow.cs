using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Pegline
{
    sealed class HeldCardWindow : Window
    {
        public HeldCardWindow(Pegged item, Action copy)
        {
            Title = Loc.L("Held card", "Tarjeta flotante", "悬浮卡片");
            Width = 460;
            Height = item.IsNote ? 280 : 360;
            MinWidth = 250;
            MinHeight = 170;
            Topmost = true;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var body = new DockPanel { Margin = new Thickness(10) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
            DockPanel.SetDock(actions, Dock.Top);
            body.Children.Add(actions);
            VideoWindow.Button(actions, Loc.L("Copy", "Copiar", "复制"), copy);
            VideoWindow.Button(actions, Loc.L("Return to line", "Volver al tendedero", "挂回绳上"), Close);
            FrameworkElement content;
            if (item.IsNote)
                content = new TextBox
                {
                    Text = Notes.Read(item.Path) ?? "",
                    IsReadOnly = true,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Padding = new Thickness(10),
                    FontSize = 14
                };
            else
                content = new Image { Source = Thumbnails.Load(item.Path, 1600) ?? item.Thumb, Stretch = Stretch.Uniform };
            System.Windows.Automation.AutomationProperties.SetName(content, Path.GetFileName(item.Path));
            body.Children.Add(content);
            Content = body;
            PreviewKeyDown += (sender, args) =>
            {
                if (args.Key != Key.Escape) return;
                args.Handled = true;
                Close();
            };
        }
    }
}

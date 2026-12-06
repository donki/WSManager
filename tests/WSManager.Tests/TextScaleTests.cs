using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SocWsManager.App;
using SocWsManager.App.Services;
using SocWsManager.Scm;
using SocWsManager.Services;
using WpfApplication = System.Windows.Application;

namespace SocWsManager.Tests;

/// <summary>Letra grande de Windows (General 6.5) y el banco de la bandeja aislada.</summary>
[Collection("Wpf")]
public sealed class TextScaleTests(WpfFixture ui) : IDisposable
{
    public void Dispose() => ui.Run(() =>
    {
        TextScale.Use(1);
        Seed.RemoveAll();
    });

    private static readonly Rect Screen = new(0, 0, 1920, 1040);

    [Fact]
    public void El_factor_sale_del_porcentaje_de_Windows()
    {
        Assert.Equal(1, TextScale.FromPercent(null));
        Assert.Equal(1, TextScale.FromPercent(100));
        Assert.Equal(1, TextScale.FromPercent("150"));
        Assert.Equal(1.5, TextScale.FromPercent(150));
        Assert.Equal(2.25, TextScale.FromPercent(300));
        Assert.InRange(TextScale.Read(), 1, 2.25);
    }

    [Fact]
    public void La_ventana_y_su_contenido_crecen_lo_mismo_sin_salirse_de_la_pantalla()
    {
        ui.Run(() =>
        {
            var w = new Window { Width = 400, Height = 300, MinWidth = 200, MinHeight = 100, Content = new Grid(), WindowStartupLocation = WindowStartupLocation.CenterScreen };
            TextScale.Apply(w, 1.5, Screen);
            Assert.Equal(1.5, Assert.IsType<ScaleTransform>(((Grid)w.Content).LayoutTransform).ScaleX);
            Assert.Equal((600, 450, 300, 150), (w.Width, w.Height, w.MinWidth, w.MinHeight));
            Assert.Equal((660, 295), (w.Left, w.Top));
            TextScale.Apply(w, 1.5, Screen);   // una sola vez
            Assert.Equal(600, w.Width);

            var big = new Window { Width = 1100, Height = 900, Content = new Grid(), Left = 50, Top = 50 };
            TextScale.Apply(big, 1.5, Screen);
            Assert.Equal((1650, 1040, 0, 0), (big.Width, big.Height, big.Left, big.Top));

            var owner = new Window { Left = 100, Top = 100, Width = 800, Height = 600 };
            WpfFixture.WithHandle(owner);
            var prompt = new Window { Owner = owner, Width = 300, SizeToContent = SizeToContent.Height, Content = new Grid(), WindowStartupLocation = WindowStartupLocation.CenterOwner };
            TextScale.Apply(prompt, 2, Screen);
            Assert.Equal(600, prompt.Width);
            Assert.Equal(0, prompt.Left);   // centrada en el dueño (sin enseñar: mide 0) y sin salirse
            Assert.True(double.IsNaN(prompt.Height));

            var maximized = new Window { Width = 400, Height = 300, Content = new Grid(), WindowState = WindowState.Maximized };
            TextScale.Apply(maximized, 1.5, Screen);
            Assert.Equal(600, maximized.Width);

            var empty = new Window { Width = 400 };
            TextScale.Apply(empty, 1.5, Screen);   // sin contenido que ampliar: nada
            Assert.Equal(400, empty.Width);
            owner.Close();
        });
    }

    [Fact]
    public void Al_cargarse_una_ventana_se_amplia_solo_con_letra_grande()
    {
        ui.Run(() =>
        {
            var w = new Window { Width = 400, Height = 300, Content = new Grid() };
            TextScale.Use(1);
            TextScale.OnLoaded(w, null);
            Assert.Equal(400, w.Width);
            TextScale.Use(1.25);
            TextScale.OnLoaded(new Grid(), null);
            TextScale.OnLoaded(w, null);
            Assert.Equal(500, Math.Round(w.Width));
        });
    }

    [Fact]
    public void Los_menus_toman_la_ampliacion()
    {
        ui.Run(() =>
        {
            var app = (App.App)WpfApplication.Current;
            Seed.Service("Grande");
            Size Measure()
            {
                var menu = app.BuildTrayMenu();
                menu.ApplyTemplate();
                menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return menu.DesiredSize;
            }
            TextScale.Use(1);
            var normal = Measure();
            TextScale.Use(1.5);
            var large = Measure();
            Assert.InRange(large.Width / normal.Width, 1.45, 1.55);
            Assert.InRange(large.Height / normal.Height, 1.45, 1.55);
        });
    }

    [Fact]
    public void Una_parada_inesperada_sale_en_rojo_hasta_que_vuelve_a_arrancar()
    {
        ui.Run(() =>
        {
            Seed.Service("Caido");
            var list = WsmContext.List;
            WsmContext.Scm.Start("Caido");
            list.Refresh();
            WsmContext.Scm.Control("Caido", ServiceControl.Stop);
            Assert.Equal(["Caido"], list.Refresh());
            Assert.True(list.StoppedUnexpectedly("Caido"));
            var w = new MainWindow();
            w.ShowRows(list.Rows);
            var view = ((IEnumerable<RowView>)w.ServiceList.ItemsSource).Single(v => v.Name == "Caido");
            Assert.Same(WpfApplication.Current.FindResource("Danger"), view.Dot);
            var item = ((App.App)WpfApplication.Current).BuildTrayMenu().Items.OfType<MenuItem>().First();
            Assert.Same(WpfApplication.Current.FindResource("Danger"), ((TextBlock)item.Icon).Foreground);

            list.Refresh();   // sigue parado: sigue en rojo
            Assert.True(list.StoppedUnexpectedly("Caido"));
            WsmContext.Scm.Start("Caido");
            list.Refresh();
            Assert.False(list.StoppedUnexpectedly("Caido"));

            WsmContext.Scm.Control("Caido", ServiceControl.Stop);
            list.Refresh();
            Seed.RemoveAll();
            Assert.False(list.StoppedUnexpectedly("Caido"));
        });
    }

#if DEBUG
    [Fact]
    public void Las_ordenes_de_la_bandeja_aislada()
    {
        ui.Run(() =>
        {
            var app = (App.App)WpfApplication.Current;
            void Run(string line) => TrayDemo.Execute(app, null, line);
            Run("cli install Demo C:\\apps\\demo.exe");
            Run("cli start Demo");
            Assert.Equal(ServiceState.Running, WsmContext.Scm.Status("Demo").State);
            Run("cli stop Demo");
            Assert.True(WsmContext.List.StoppedUnexpectedly("Demo"));
            Run("import Demo");
            Assert.True(WsmContext.List.Rows.Single(r => r.Name == "Demo").Imported);
            Run("theme light");
            Assert.False(ThemeManager.IsDark);
            Run("theme dark");
            Assert.True(ThemeManager.IsDark);
            Run("menu");
            Run("submenu 0");
            Run("desconocida");

            App.App.MainView?.Close();
            Run("editor Demo");
            WpfFixture.PumpUntil(() => ui.Dialogs.Count == 1);
            var editor = Assert.IsType<ServiceEditorWindow>(ui.Dialogs[0]);
            Run("guide");
            WpfFixture.PumpUntil(() => ui.Dialogs.Count == 2);
            var guide = Assert.IsType<GuideWindow>(ui.Dialogs[1]);
            Run("click GuideNextButton");
            Run("tab 3");
            Assert.Equal(3, editor.Tabs.SelectedIndex);
            Run("close");
            Assert.DoesNotContain(editor, WpfApplication.Current.Windows.OfType<Window>());
            Assert.DoesNotContain(guide, WpfApplication.Current.Windows.OfType<Window>());
            Assert.EndsWith("demo.txt", TrayDemo.CommandFile);
        });
    }

    [Fact]
    public void Las_ordenes_se_leen_del_fichero_y_se_borra()
    {
        ui.Run(() =>
        {
            var app = (App.App)WpfApplication.Current;
            TrayDemo.Start(app, null);
            File.WriteAllLines(TrayDemo.CommandFile, ["cli install Fichero C:\\apps\\f.exe", "", "theme dark"]);
            WpfFixture.PumpUntil(() => !File.Exists(TrayDemo.CommandFile));
            WpfFixture.PumpUntil(() => WsmContext.Scm.Exists("Fichero"));
        });
    }
#endif
}

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace BurgerShop;

class Patty
{
    public double[] Side = new double[2];
    public int Down;
}

class Customer
{
    public HashSet<string> Toppings = new();
    public double Max = 45, Left = 45;
    public Border Card = null!;
    public ProgressBar Bar = null!;
}

class Slot
{
    public Border Box = null!;
    public TextBlock Icon = null!, Status = null!, LA = null!, LB = null!;
    public ProgressBar A = null!, B = null!;
}

class Upgrade
{
    public string Name = "", Desc = "";
    public int[] Costs = Array.Empty<int>();
    public int Level;
    public Action Apply = () => { };
    public Button? Btn;
    public bool Maxed => Level >= Costs.Length;
    public int Cost => Costs[Math.Min(Level, Costs.Length - 1)];
}

public partial class MainWindow : Window
{
    static readonly (string Icon, string Name)[] Tops = { ("🧀", "Cheese"), ("🥬", "Lettuce"), ("🍅", "Tomato") };

    static SolidColorBrush Hex(string h) => new((Color)ColorConverter.ConvertFromString(h));
    static readonly Brush ZRaw = Hex("#FF8A80"), ZGood = Hex("#66BB6A"), ZOver = Hex("#FFB300"), ZBurnt = Hex("#8B2E2E");

    readonly Random rng = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    readonly Stopwatch clock = Stopwatch.StartNew();
    double last;

    int money, served, slotCount = 4, heat, meat, maxCustomers = 3;
    bool autoFlip;
    double spawnIn = 1;

    readonly List<Patty?> patties = new();
    readonly List<Slot> slots = new();
    readonly List<Customer> customers = new();
    readonly List<double> tray = new();
    readonly HashSet<string> build = new();
    readonly Dictionary<string, Button> topButtons = new();
    List<Upgrade> upgrades = new();

    TextBlock moneyText = null!, statsText = null!, trayText = null!, buildText = null!, msgText = null!;
    WrapPanel customerPanel = null!;
    UniformGrid grillPanel = null!;
    StackPanel upgradePanel = null!;

    const double GoodMin = 55;
    double PerfectMax => 85 + 8 * heat;
    double Burn => 100 + 8 * heat;

    public MainWindow()
    {
        InitializeComponent();
        FontFamily = new FontFamily("Segoe UI, Segoe UI Emoji");
        BuildUi();
        BuildGrill();
        BuildUpgrades();
        Say("Click a grill slot to add a patty. Flip it once a side is cooked, take it when both bars are green. Pick toppings, then click the customer!");
        timer.Tick += (_, _) => Tick();
        timer.Start();
    }

    void BuildUi()
    {
        Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });

        var main = new Grid { Margin = new Thickness(16) };
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.Children.Add(main);

        var header = new StackPanel { Orientation = Orientation.Horizontal };
        moneyText = new TextBlock { FontSize = 30, FontWeight = FontWeights.Bold, Foreground = Hex("#FFD54F"), Margin = new Thickness(0, 0, 30, 0) };
        statsText = new TextBlock { FontSize = 18, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        header.Children.Add(moneyText);
        header.Children.Add(statsText);
        main.Children.Add(header);

        customerPanel = new WrapPanel { MinHeight = 150, Margin = new Thickness(0, 12, 0, 0) };
        Grid.SetRow(customerPanel, 1);
        main.Children.Add(customerPanel);

        grillPanel = new UniformGrid { Rows = 2 };
        var grillBox = new Border
        {
            Background = Hex("#1E1E1E"), CornerRadius = new CornerRadius(14),
            Padding = new Thickness(8), Margin = new Thickness(0, 8, 0, 8), Child = grillPanel
        };
        Grid.SetRow(grillBox, 2);
        main.Children.Add(grillBox);

        var bottom = new StackPanel();
        trayText = new TextBlock { FontSize = 20, Foreground = Brushes.White };
        buildText = new TextBlock { FontSize = 20, Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 0) };
        var topRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        foreach (var (icon, name) in Tops)
        {
            var tb = new Button
            {
                Content = icon + " " + name, FontSize = 18, Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0), Foreground = Brushes.White, Background = Hex("#555")
            };
            tb.Click += (_, _) =>
            {
                if (!build.Remove(icon)) build.Add(icon);
                RefreshToppingButtons();
            };
            topButtons[icon] = tb;
            topRow.Children.Add(tb);
        }
        var clear = new Button
        {
            Content = "🧹 Clear burger", FontSize = 18, Padding = new Thickness(14, 6, 14, 6),
            Foreground = Brushes.White, Background = Hex("#555")
        };
        clear.Click += (_, _) => { build.Clear(); RefreshToppingButtons(); };
        topRow.Children.Add(clear);
        msgText = new TextBlock { FontSize = 16, Foreground = Hex("#FFD54F"), TextWrapping = TextWrapping.Wrap, MinHeight = 44 };
        bottom.Children.Add(trayText);
        bottom.Children.Add(buildText);
        bottom.Children.Add(topRow);
        bottom.Children.Add(msgText);
        Grid.SetRow(bottom, 3);
        main.Children.Add(bottom);

        var sideStack = new StackPanel();
        sideStack.Children.Add(new TextBlock
        {
            Text = "🛒 Upgrades", FontSize = 22, FontWeight = FontWeights.Bold,
            Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 8)
        });
        upgradePanel = new StackPanel();
        sideStack.Children.Add(upgradePanel);
        var side = new Border
        {
            Background = Hex("#1B120C"), Padding = new Thickness(12),
            Child = new ScrollViewer { Content = sideStack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        Grid.SetColumn(side, 1);
        Root.Children.Add(side);
    }

    void BuildGrill()
    {
        grillPanel.Children.Clear();
        slots.Clear();
        while (patties.Count < slotCount) patties.Add(null);
        for (int i = 0; i < slotCount; i++)
        {
            int idx = i;
            var s = new Slot();
            s.Icon = new TextBlock { FontSize = 44, HorizontalAlignment = HorizontalAlignment.Center };
            s.Status = new TextBlock
            {
                Foreground = Brushes.White, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 6)
            };
            s.LA = new TextBlock { FontSize = 11, Foreground = Hex("#BBBBBB"), Margin = new Thickness(10, 0, 10, 0) };
            s.LB = new TextBlock { FontSize = 11, Foreground = Hex("#BBBBBB"), Margin = new Thickness(10, 4, 10, 0) };
            s.A = new ProgressBar { Maximum = 140, Height = 10, Margin = new Thickness(10, 2, 10, 2), Background = Hex("#444"), BorderThickness = new Thickness(0) };
            s.B = new ProgressBar { Maximum = 140, Height = 10, Margin = new Thickness(10, 2, 10, 2), Background = Hex("#444"), BorderThickness = new Thickness(0) };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(s.Icon);
            sp.Children.Add(s.Status);
            sp.Children.Add(s.LA);
            sp.Children.Add(s.A);
            sp.Children.Add(s.LB);
            sp.Children.Add(s.B);
            s.Box = new Border
            {
                Margin = new Thickness(6), CornerRadius = new CornerRadius(12), Background = Hex("#333333"),
                BorderBrush = Hex("#777777"), BorderThickness = new Thickness(2), Child = sp, Cursor = Cursors.Hand
            };
            s.Box.MouseLeftButtonDown += (_, _) => SlotClick(idx);
            slots.Add(s);
            grillPanel.Children.Add(s.Box);
        }
    }

    void BuildUpgrades()
    {
        if (upgrades.Count == 0)
        {
            upgrades = new()
            {
                new Upgrade { Name = "🔥 Bigger grill", Desc = "+2 patty slots", Costs = new[] { 40, 110 }, Apply = () => { slotCount += 2; BuildGrill(); } },
                new Upgrade { Name = "🎛️ Heat control", Desc = "Wider perfect zone, slower burning", Costs = new[] { 25, 50, 90, 140 }, Apply = () => heat++ },
                new Upgrade { Name = "🪑 Bigger counter", Desc = "One more customer at a time", Costs = new[] { 50, 120 }, Apply = () => maxCustomers++ },
                new Upgrade { Name = "🥩 Premium meat", Desc = "+$2 per burger", Costs = new[] { 60, 150, 300 }, Apply = () => meat++ },
                new Upgrade { Name = "🤖 Robo spatula", Desc = "Flips your patties for you", Costs = new[] { 250 }, Apply = () => autoFlip = true },
            };
        }
        upgradePanel.Children.Clear();
        foreach (var u in upgrades)
        {
            var up = u;
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = $"{up.Name}  (Lv {up.Level}/{up.Costs.Length})", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            stack.Children.Add(new TextBlock { Text = up.Desc, FontSize = 12, Foreground = Hex("#CCCCCC"), TextWrapping = TextWrapping.Wrap });
            var btn = new Button { Content = up.Maxed ? "MAX" : $"Buy for ${up.Cost}", Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(8, 4, 8, 4) };
            btn.Click += (_, _) => Buy(up);
            up.Btn = btn;
            stack.Children.Add(btn);
            upgradePanel.Children.Add(new Border
            {
                Background = Hex("#3A2A1E"), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 8), Child = stack
            });
        }
    }

    void Buy(Upgrade u)
    {
        if (u.Maxed || money < u.Cost) return;
        money -= u.Cost;
        u.Level++;
        u.Apply();
        Say($"Bought {u.Name}!");
        BuildUpgrades();
    }

    void Tick()
    {
        double now = clock.Elapsed.TotalSeconds;
        double dt = Math.Min(now - last, 0.2);
        last = now;

        foreach (var p in patties)
        {
            if (p == null) continue;
            p.Side[p.Down] = Math.Min(140, p.Side[p.Down] + 11 * dt);
            p.Side[1 - p.Down] = Math.Min(140, p.Side[1 - p.Down] + 1.2 * dt);
            if (autoFlip && p.Side[p.Down] >= GoodMin && p.Side[1 - p.Down] < GoodMin)
                p.Down = 1 - p.Down;
        }

        spawnIn -= dt;
        if (spawnIn <= 0)
        {
            spawnIn = 6 + rng.NextDouble() * 5;
            if (customers.Count < maxCustomers) AddCustomer();
        }

        for (int i = customers.Count - 1; i >= 0; i--)
        {
            customers[i].Left -= dt;
            if (customers[i].Left <= 0)
            {
                RemoveCustomer(customers[i]);
                Say("😤 A customer got tired of waiting and left.");
            }
        }

        Refresh();
    }

    void AddCustomer()
    {
        var c = new Customer();
        foreach (var t in Tops)
            if (rng.NextDouble() < 0.45) c.Toppings.Add(t.Icon);

        string[] faces = { "😀", "🙂", "😎", "🤠", "😋", "🥳" };
        var face = new TextBlock { Text = faces[rng.Next(faces.Length)], FontSize = 36, HorizontalAlignment = HorizontalAlignment.Center };
        var order = new TextBlock
        {
            Text = "🍔 " + Fmt(c.Toppings), FontSize = 20, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var hint = new TextBlock { Text = "click to serve", FontSize = 11, Foreground = Hex("#CCCCCC"), HorizontalAlignment = HorizontalAlignment.Center };
        c.Bar = new ProgressBar { Maximum = c.Max, Value = c.Left, Height = 8, Margin = new Thickness(10, 4, 10, 8), Background = Hex("#444"), BorderThickness = new Thickness(0) };
        var sp = new StackPanel();
        sp.Children.Add(face);
        sp.Children.Add(order);
        sp.Children.Add(hint);
        sp.Children.Add(c.Bar);
        c.Card = new Border
        {
            Width = 140, Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(12),
            Background = Hex("#5A3E2B"), BorderBrush = Hex("#C8964B"), BorderThickness = new Thickness(2),
            Child = sp, Cursor = Cursors.Hand
        };
        c.Card.MouseLeftButtonDown += (_, _) => Serve(c);
        customers.Add(c);
        customerPanel.Children.Add(c.Card);
    }

    void RemoveCustomer(Customer c)
    {
        customers.Remove(c);
        customerPanel.Children.Remove(c.Card);
    }

    string Fmt(HashSet<string> set) => string.Join(" ", Tops.Select(t => t.Icon).Where(set.Contains));

    void SlotClick(int i)
    {
        var p = patties[i];
        if (p == null) { patties[i] = new Patty(); return; }

        if (p.Side[0] > Burn || p.Side[1] > Burn)
        {
            patties[i] = null;
            Say("🗑️ Burnt patty thrown away.");
            return;
        }
        if (p.Side[0] >= GoodMin && p.Side[1] >= GoodMin)
        {
            if (tray.Count >= 6) { Say("Your tray is full! Serve some burgers first."); return; }
            tray.Add((Quality(p.Side[0]) + Quality(p.Side[1])) / 2);
            patties[i] = null;
            Say("Patty added to your tray 🍔");
            return;
        }
        p.Down = 1 - p.Down;
    }

    double Quality(double v) => v <= PerfectMax ? 1.0 : 0.6;

    void Serve(Customer c)
    {
        if (tray.Count == 0) { Say("Your tray is empty. Cook a patty first!"); return; }
        if (!build.SetEquals(c.Toppings)) { Say("Wrong toppings! Check the order 🧐"); return; }

        double q = tray.Max();
        tray.Remove(q);
        int price = 6 + c.Toppings.Count + 2 * meat;
        int tip = (int)Math.Round(price * 0.6 * q * (c.Left / c.Max));
        money += price + tip;
        served++;
        build.Clear();
        RefreshToppingButtons();
        RemoveCustomer(c);
        Say($"Yum! +${price} and a ${tip} tip 🎉");
    }

    Brush Zone(double v) => v < GoodMin ? ZRaw : v <= PerfectMax ? ZGood : v <= Burn ? ZOver : ZBurnt;

    void Say(string msg) => msgText.Text = msg;

    void RefreshToppingButtons()
    {
        foreach (var kv in topButtons)
            kv.Value.Background = build.Contains(kv.Key) ? Hex("#C8964B") : Hex("#555");
    }

    void Refresh()
    {
        moneyText.Text = $"💵 ${money}";
        statsText.Text = $"Burgers served: {served}";
        trayText.Text = tray.Count == 0 ? "Tray: empty" : "Tray: " + string.Concat(Enumerable.Repeat("🍔", tray.Count));
        buildText.Text = "Burger in progress: 🍔 " + Fmt(build);

        for (int i = 0; i < slots.Count; i++)
        {
            var s = slots[i];
            var p = patties[i];
            if (p == null)
            {
                s.Icon.Text = "➕";
                s.Status.Text = "Click to add a patty";
                s.LA.Text = ""; s.LB.Text = "";
                s.A.Value = 0; s.B.Value = 0;
                continue;
            }
            s.A.Value = p.Side[0];
            s.B.Value = p.Side[1];
            s.A.Foreground = Zone(p.Side[0]);
            s.B.Foreground = Zone(p.Side[1]);
            s.LA.Text = p.Down == 0 ? "Side 1  🔥 on the grill" : "Side 1";
            s.LB.Text = p.Down == 1 ? "Side 2  🔥 on the grill" : "Side 2";
            bool burnt = p.Side[0] > Burn || p.Side[1] > Burn;
            bool ready = p.Side[0] >= GoodMin && p.Side[1] >= GoodMin;
            s.Icon.Text = burnt ? "💀" : ready ? "🍔" : "🥩";
            s.Status.Text = burnt ? "Burnt! Click to bin it"
                : ready ? "Ready! Click to take it"
                : p.Side[p.Down] >= GoodMin ? "Flip it! (click)"
                : "Cooking...";
        }

        foreach (var c in customers)
        {
            c.Bar.Value = c.Left;
            double f = c.Left / c.Max;
            c.Bar.Foreground = f > 0.5 ? ZGood : f > 0.25 ? ZOver : ZRaw;
        }

        foreach (var u in upgrades)
            if (u.Btn != null) u.Btn.IsEnabled = !u.Maxed && money >= u.Cost;
    }
}

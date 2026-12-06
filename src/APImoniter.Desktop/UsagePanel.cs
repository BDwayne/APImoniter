using System.Globalization;
using APImoniter.Core;

namespace APImoniter.Desktop;

internal sealed class UsagePanel : Form
{
    private const string Missing = "未提供";
    private const string NoRecords = "无记录";

    private sealed record ScenarioOption(DemoScenario Scenario, string Name)
    {
        public override string ToString() => Name;
    }

    private static readonly ScenarioOption[] Scenarios =
    [
        new(DemoScenario.Normal, "正常"),
        new(DemoScenario.Zero, "已知零"),
        new(DemoScenario.NoRecords, NoRecords),
        new(DemoScenario.PartialUnknown, "部分未知"),
        new(DemoScenario.Failure, "模拟失败"),
    ];

    private readonly ComboBox _scenario = new()
    {
        AccessibleName = "演示场景",
        DropDownStyle = ComboBoxStyle.DropDownList,
        Dock = DockStyle.Fill,
        TabIndex = 1,
    };
    private readonly Button _refresh = new() { Text = "刷新(&R)", AutoSize = true, TabIndex = 2 };
    private readonly Label _source = CreateLabel("");
    private readonly Label _lastSuccess = CreateLabel("");
    private readonly Label _window = CreateLabel("");
    private readonly TableLayoutPanel _models = CreateTable(46, 25, 29);
    private readonly Label _status;
    private readonly Label _requests;
    private readonly Label _tokens;
    private readonly Label _cost;
    private readonly Font _headingFont;
    private readonly Font _sectionFont;
    private readonly Font _numberFont;
    private RefreshState? _rendered;

    public UsagePanel(Icon icon)
    {
        SuspendLayout();
        Text = "APImoniter";
        Icon = icon;
        ClientSize = new Size(444, 456);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        _headingFont = new Font(Font.FontFamily, Font.Size + 4, FontStyle.Bold);
        _sectionFont = new Font(Font, FontStyle.Bold);
        _numberFont = new Font(Font.FontFamily, Font.Size + 3, FontStyle.Bold);
        _status = CreateLabel("", _sectionFont);
        _requests = CreateLabel("", _numberFont);
        _tokens = CreateLabel("", _numberFont);
        _cost = CreateLabel("", _numberFont);

        _scenario.Items.AddRange(Scenarios);
        _scenario.SelectedIndex = 0;
        _scenario.SelectedIndexChanged += (_, _) => ScenarioChanged?.Invoke(this, EventArgs.Empty);
        _refresh.Click += (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty);

        var contents = CreateTable(100);
        contents.Padding = new Padding(18, 14, 18, 14);
        AddRow(contents, CreateLabel("演示数据 · 未接入", _headingFont));
        AddRow(contents, CreateLabel("演示 Key  DEMO-01"));
        AddRow(contents, CreateToolbar());
        AddRow(contents, _status);
        AddRow(contents, _source);
        AddRow(contents, _lastSuccess);
        AddRow(contents, CreateSectionLabel("统计区间（本地时间，含起点、不含终点）"));
        AddRow(contents, _window);
        AddRow(contents, CreateMetrics());
        AddRow(contents, CreateSectionLabel("模型分类"));
        AddRow(contents, _models);

        var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, TabStop = false };
        viewport.Controls.Add(contents);
        Controls.Add(viewport);
        ResumeLayout();
    }

    public DemoScenario SelectedScenario => ((ScenarioOption)_scenario.SelectedItem!).Scenario;

    public event EventHandler? RefreshRequested;
    public event EventHandler? ScenarioChanged;

    public void Render(RefreshState state)
    {
        if (_rendered == state)
        {
            return;
        }

        _refresh.Enabled = !state.IsRefreshing;
        _status.Text = StatusText(state);
        if (_rendered is null || _rendered.LastSuccess != state.LastSuccess)
        {
            RenderSnapshot(state.LastSuccess);
        }

        _rendered = state;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5)
        {
            if (_refresh.Enabled)
            {
                RefreshRequested?.Invoke(this, EventArgs.Empty);
            }

            return true;
        }

        if (keyData == Keys.Escape && !_scenario.DroppedDown)
        {
            Hide();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _headingFont.Dispose();
            _sectionFont.Dispose();
            _numberFont.Dispose();
        }
    }

    private TableLayoutPanel CreateToolbar()
    {
        var toolbar = CreateTable(100);
        toolbar.Margin = new Padding(0, 8, 0, 5);
        toolbar.ColumnCount = 3;
        toolbar.ColumnStyles.Clear();
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var label = CreateLabel("场景(&S)");
        label.TabIndex = 0;
        label.Margin = new Padding(0, 0, 8, 0);
        AddRow(toolbar, label, _scenario, _refresh);
        return toolbar;
    }

    private TableLayoutPanel CreateMetrics()
    {
        var metrics = CreateTable(33, 33, 34);
        metrics.Margin = new Padding(0, 9, 0, 2);
        AddRow(metrics, CreateLabel("请求数"), CreateLabel("Token"), CreateLabel("演示费用"));
        AddRow(metrics, _requests, _tokens, _cost);
        return metrics;
    }

    private void RenderSnapshot(SuccessfulRefresh? success)
    {
        if (success is null)
        {
            _source.Text = "来源  本地演示";
            _lastSuccess.Text = "上次成功  从未";
            _window.Text = "暂无数据";
            _requests.Text = _tokens.Text = _cost.Text = "-";
            RenderModels("暂无数据");
            return;
        }

        var snapshot = success.Snapshot;
        var records = snapshot.Records;
        _source.Text = $"来源  本地演示 · {Scenarios.First(x => x.Scenario == success.Scenario).Name}";
        _lastSuccess.Text = $"上次成功  {FormatLocal(success.CompletedAtUtc)}";
        _window.Text = $"{FormatLocal(snapshot.Window.StartInclusive)}\r\n至 {FormatLocal(snapshot.Window.EndExclusive)}";
        _requests.Text = records is null ? NoRecords : FormatCount(records.Requests);
        _tokens.Text = records is null ? NoRecords : FormatCount(records.Tokens);
        _cost.Text = records is null ? NoRecords : FormatCost(records.Cost);
        RenderModels(records is null ? NoRecords : Missing, records);
    }

    private void RenderModels(string emptyText, UsageRecords? records = null)
    {
        _models.SuspendLayout();
        while (_models.Controls.Count > 0)
        {
            _models.Controls[0].Dispose();
        }

        _models.RowStyles.Clear();
        _models.RowCount = 0;
        if (records?.Models is { } models && !models.IsDefaultOrEmpty)
        {
            AddRow(_models, CreateLabel("模型", _sectionFont), CreateLabel("请求数", _sectionFont), CreateLabel("Token", _sectionFont));
            foreach (var model in models)
            {
                AddRow(_models, CreateLabel(model.Model), CreateLabel(FormatCount(model.Requests)), CreateLabel(FormatCount(model.Tokens)));
            }
        }
        else
        {
            var label = CreateLabel(records?.Models is not null ? "无模型记录" : emptyText);
            AddRow(_models, label);
            _models.SetColumnSpan(label, _models.ColumnCount);
        }

        _models.ResumeLayout();
    }

    private Label CreateSectionLabel(string text)
    {
        var label = CreateLabel(text, _sectionFont);
        label.Margin = new Padding(0, 9, 0, 2);
        return label;
    }

    private static string StatusText(RefreshState state)
    {
        string data = state.LastSuccess is null ? "暂无可显示数据" : "显示旧数据";
        if (state.IsExpired)
        {
            data = "旧数据已过期";
        }

        if (state.IsRefreshing)
        {
            return $"正在刷新 · {data}";
        }

        if (state.RefreshFailed)
        {
            return $"刷新失败 · {data}";
        }

        if (state.LastSuccess is null || state.IsExpired)
        {
            return data;
        }

        return state.LastSuccess.Scenario == state.Scenario ? "刷新成功" : "场景已切换 · 显示旧数据";
    }

    private static string FormatLocal(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, TimeZoneInfo.Local)
        .ToString("yyyy-MM-dd HH:mm:ss 'UTC'zzz", CultureInfo.InvariantCulture);

    private static string FormatCount(long? value) => value?.ToString("N0", CultureInfo.CurrentCulture) ?? Missing;

    private static string FormatCost(UsageCost? cost) => cost is null
        ? Missing
        : $"{cost.Amount.ToString("N2", CultureInfo.CurrentCulture)} {cost.Currency}";

    private static Label CreateLabel(string text, Font? font = null)
    {
        var label = new Label { Text = text, AutoSize = true, Margin = new Padding(0, 2, 4, 2) };
        if (font is not null)
        {
            label.Font = font;
        }

        return label;
    }

    private static TableLayoutPanel CreateTable(params int[] widths)
    {
        var table = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Margin = Padding.Empty,
            ColumnCount = widths.Length,
        };

        foreach (int width in widths)
        {
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, width));
        }

        return table;
    }

    private static void AddRow(TableLayoutPanel table, params Control[] cells)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        for (int column = 0; column < cells.Length; column++)
        {
            table.Controls.Add(cells[column], column, row);
        }
    }
}

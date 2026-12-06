using APImoniter.Core;

namespace APImoniter.Desktop;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly RefreshController _refresh;
    private readonly UsagePanel _panel;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _refreshMenuItem;
    private readonly System.Windows.Forms.Timer _ageTimer = new() { Interval = 1000 };
    private bool _exiting;

    public TrayApplicationContext(RefreshController refresh, Icon windowIcon, Icon trayIcon)
    {
        _refresh = refresh;
        _panel = new UsagePanel(windowIcon);
        _panel.RefreshRequested += OnRefreshRequested;
        _panel.ScenarioChanged += OnScenarioChanged;
        _panel.FormClosing += OnPanelClosing;
        _panel.VisibleChanged += OnPanelVisibilityChanged;
        _ageTimer.Tick += (_, _) => Render();

        _menu = new ContextMenuStrip();
        _menu.Items.Add("打开(&O)", null, (_, _) => OpenPanel());
        _refreshMenuItem = new ToolStripMenuItem("刷新(&R)", null, OnRefreshRequested);
        _menu.Items.Add(_refreshMenuItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("退出(&X)", null, (_, _) => ExitThread());

        _tray = new NotifyIcon
        {
            Icon = trayIcon,
            Text = "APImoniter · 演示数据",
            ContextMenuStrip = _menu,
        };
        _tray.MouseClick += OnTrayClick;
        _tray.Visible = true;

        Application.Idle += OnFirstIdle;
    }

    private async void OnFirstIdle(object? sender, EventArgs e)
    {
        Application.Idle -= OnFirstIdle;
        await RefreshAndRenderAsync();
    }

    private async void OnRefreshRequested(object? sender, EventArgs e) => await RefreshAndRenderAsync();

    private async void OnScenarioChanged(object? sender, EventArgs e)
    {
        _refresh.SelectScenario(_panel.SelectedScenario);
        await RefreshAndRenderAsync();
    }

    private async Task RefreshAndRenderAsync()
    {
        if (_exiting)
        {
            return;
        }

        Task refresh = _refresh.RefreshAsync();
        Render();
        await refresh;
        if (!_exiting)
        {
            Render();
        }
    }

    private void Render()
    {
        RefreshState state = _refresh.GetState();
        _refreshMenuItem.Enabled = !state.IsRefreshing;
        _panel.Render(state);
    }

    private void OnTrayClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (_panel.Visible && _panel.WindowState != FormWindowState.Minimized)
            {
                _panel.Hide();
            }
            else
            {
                OpenPanel();
            }
        }
    }

    private void OpenPanel()
    {
        Render();
        if (_panel.WindowState == FormWindowState.Minimized)
        {
            _panel.WindowState = FormWindowState.Normal;
        }

        _panel.Show();
        _panel.Activate();
    }

    private void OnPanelVisibilityChanged(object? sender, EventArgs e)
    {
        _ageTimer.Enabled = !_exiting && _panel.Visible;
    }

    private void OnPanelClosing(object? sender, FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && !_exiting)
        {
            e.Cancel = true;
            _panel.Hide();
            return;
        }

        ExitThread();
    }

    protected override void ExitThreadCore()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        _refresh.Stop();
        _ageTimer.Stop();
        _tray.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _exiting = true;
            Application.Idle -= OnFirstIdle;
            _refresh.Stop();
            _tray.Dispose();
            _menu.Dispose();
            _panel.Dispose();
            _ageTimer.Dispose();
        }

        base.Dispose(disposing);
    }
}

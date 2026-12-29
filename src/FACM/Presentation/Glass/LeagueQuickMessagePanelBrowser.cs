using System;
using System.Drawing;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using FACM.Presentation.Glass;
using FACM.Services;
using FACM.Theming;
using Microsoft.Web.WebView2.WinForms;

namespace FACM.League
{
    internal sealed partial class LeagueQuickMessagePanelForm
    {
        private WebView2 _web;
        private bool _loaded;
        private int _version, _hover = -1;
        private string[] _items;
        internal bool Ready { get; private set; }

        private async void InitializePanelBrowser()
        {
            try
            {
                // Keep the browser out of the keyboard focus chain. The non-activating
                // host handles pointer hit tests against the ten equal-height web rows.
                _web = new WebView2 { Dock = DockStyle.Fill, TabStop = false, Enabled = false,
                    AllowExternalDrop = false, DefaultBackgroundColor = FacmDesignSystem.Surface };
                Controls.Add(_web);
                var handle = Handle;
                var environment = await UnifiedWebView2Bundle.GetEnvironmentAsync();
                if (IsDisposed) return;
                await _web.EnsureCoreWebView2Async(environment);
                if (IsDisposed) return;
                var core = _web.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                var initial = true;
                core.NavigationStarting += (s, e) => { e.Cancel = !initial; initial = false; };
                core.NewWindowRequested += (s, e) => e.Handled = true;
                core.PermissionRequested += (s, e) => e.State = Microsoft.Web.WebView2.Core.CoreWebView2PermissionState.Deny;
                core.DownloadStarting += (s, e) => e.Cancel = true;
                core.ProcessFailed += (s, e) => FailPanel();
                core.WebMessageReceived += (s, e) =>
                {
                    if (IsDisposed) return;
                    var message = e.TryGetWebMessageAsString();
                    if (message == "ready") { _loaded = true; RenderItems(); }
                    else if (message == _version.ToString()) Ready = true;
                };
                using (var stream = typeof(LeagueQuickMessagePanelForm).Assembly.GetManifestResourceStream(
                    "FACM.Presentation.Glass.GGman-Quick-Panel.html"))
                using (var reader = new StreamReader(stream)) core.NavigateToString(reader.ReadToEnd());
            }
            catch (Exception error)
            {
                AppLog.Info("Quick panel WebView2 unavailable: " + error.GetType().Name);
                FailPanel();
            }
        }

        private void FailPanel()
        {
            Ready = _loaded = false;
            if (!IsDisposed) Hide();
        }

        internal void SetItems(string[] presets)
        {
            _items = presets;
            _hover = -1;
            Cursor = Cursors.Default;
            _version++;
            Ready = false;
            RenderItems();
        }

        private void RenderItems()
        {
            if (!_loaded || _items == null) return;
            var payload = new JavaScriptSerializer().Serialize(new
            {
                version = _version, items = _items,
                colors = new
                {
                    surface = ColorTranslator.ToHtml(FacmDesignSystem.Surface),
                    ink = ColorTranslator.ToHtml(FacmDesignSystem.Text),
                    accent = ColorTranslator.ToHtml(FacmDesignSystem.Accent),
                    line = ColorTranslator.ToHtml(FacmDesignSystem.Border)
                }
            });
            try { _web.CoreWebView2.PostWebMessageAsJson(payload); }
            catch (InvalidOperationException) { FailPanel(); }
        }

        private int SlotAt(Point point)
        {
            if (!Ready || !ClientRectangle.Contains(point)) return -1;
            var index = point.Y * _items.Length / ClientSize.Height;
            return string.IsNullOrEmpty(_items[index]) ? -1 : index;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var slot = SlotAt(e.Location);
            if (e.Button == MouseButtons.Left && slot >= 0) SlotClicked?.Invoke(slot);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HoverSlot(SlotAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            HoverSlot(-1);
        }

        private void HoverSlot(int slot)
        {
            if (!Ready || slot == _hover) return;
            _hover = slot;
            Cursor = slot >= 0 ? Cursors.Hand : Cursors.Default;
            try { _web.CoreWebView2.PostWebMessageAsJson(slot.ToString()); }
            catch (InvalidOperationException) { FailPanel(); }
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Microsoft.Web.WebView2.Core;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop.Components;

internal sealed class PluginBoardViewportState
{
    // The browser validates the saved pose against the current round and room bounds.
    public JsonElement? Pose { get; set; }
    public bool InSpace { get; set; }
}

internal sealed class PluginBoardSpaceView : Grid, IDisposable
{
    private readonly Button _paper = new() { Content = "回台面", Margin = new(12, 3) };
    private readonly TextBlock _status = new() { Text = "正在展开场地…", TextWrapping = TextWrapping.Wrap, Margin = new(12) };
    private readonly Viewport _viewport;

    internal static bool Available => OperatingSystem.IsWindows();

    internal PluginBoardSpaceView(Action showPaper, Action<string, bool> inspect, PluginBoardViewportState state)
    {
        RowDefinitions = new("Auto,*");
        Children.Add(_paper);
        _paper.Click += (_, _) => showPaper();
        _viewport = new(inspect, () => _paper.Focus(), ReportStatus, state);
        SetRow(_status, 1);
        Children.Add(_status);
        SetRow(_viewport, 1);
        Children.Add(_viewport);
    }

    internal void Update(PluginBoardSpace space) => _viewport.Update(space);

    internal bool HasViewportFocus => _viewport.HasViewportFocus;

    internal bool ConsumeMovement() => _viewport.ConsumeMovement();
    internal void SetPresentationVisible(bool visible) => _viewport.SetPresentationVisible(visible);

    private void ReportStatus(string? error)
    {
        _status.Text = error;
        _status.IsVisible = error is not null;
        _viewport.IsVisible = error is null;
    }

    public void Dispose() => _viewport.Dispose();

    private sealed class Viewport(Action<string, bool> inspect, Action release, Action<string?> status, PluginBoardViewportState state) : NativeControlHost, IDisposable
    {
        private const string Origin = "https://stage.wonder.local/";
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        private static readonly IReadOnlyDictionary<string, string> Assets = new Dictionary<string, string>
        {
            ["index.html"] = "text/html; charset=utf-8", ["scene.js"] = "text/javascript; charset=utf-8",
            ["three.module.min.js"] = "text/javascript", ["three.core.min.js"] = "text/javascript"
        };
        private static Task<CoreWebView2Environment>? s_environment;
        private CoreWebView2Controller? _controller;
        private PluginBoardSpace? _space;
        private bool _ready;
        private bool _visible;
        private bool _disposed;
        private int _generation;
        private nint _window;
        private bool _moved;
        internal bool HasViewportFocus { get; private set; }

        internal void SetPresentationVisible(bool visible)
        {
            if (_visible == visible) return;
            _visible = visible;
            if (!visible) HasViewportFocus = _moved = false;
            if (_controller is not null) _controller.IsVisible = visible;
        }

        internal bool ConsumeMovement()
        {
            var moved = _moved;
            _moved = false;
            return moved;
        }

        protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
        {
            var child = base.CreateNativeControlCore(parent);
            _window = child.Handle;
            if (!_disposed && child.HandleDescriptor == "HWND") _ = StartAsync(child.Handle, ++_generation);
            else status("此环境无法打开三维场地。当前进度可以在台面继续。");
            return child;
        }

        protected override void DestroyNativeControlCore(IPlatformHandle control)
        {
            Stop();
            _window = 0;
            base.DestroyNativeControlCore(control);
        }

        private async Task StartAsync(nint window, int generation)
        {
            try
            {
                // The installed system runtime is shared; no browser is bundled or installed here.
                var directory = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wonder", "StageWebView");
                var pending = s_environment ??= CoreWebView2Environment.CreateAsync(null, directory,
                    new("--disable-background-networking --disable-sync"));
                var environment = await pending;
                if (_disposed || generation != _generation) return;
                var controller = await environment.CreateCoreWebView2ControllerAsync(window);
                if (_disposed || generation != _generation) { controller.Close(); return; }
                _controller = controller;
                controller.IsVisible = _visible;
                var web = controller.CoreWebView2;
                web.Settings.AreDefaultContextMenusEnabled = false;
                web.Settings.AreDevToolsEnabled = false;
                web.Settings.AreBrowserAcceleratorKeysEnabled = false;
                web.Settings.IsStatusBarEnabled = false;
                web.Settings.IsZoomControlEnabled = false;
                web.Settings.IsPasswordAutosaveEnabled = false;
                web.Settings.IsGeneralAutofillEnabled = false;
                web.NavigationStarting += (_, args) => args.Cancel = args.Uri != Origin + "index.html";
                web.NewWindowRequested += (_, args) => args.Handled = true;
                web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
                    CoreWebView2WebResourceRequestSourceKinds.All);
                web.WebResourceRequested += (_, args) =>
                {
                    var url = args.Request.Uri;
                    var name = url.StartsWith(Origin, StringComparison.Ordinal) ? url[Origin.Length..] : "";
                    if (Assets.TryGetValue(name, out var mime) && typeof(Viewport).Assembly
                            .GetManifestResourceStream("Wonder.BoardSpace." + name) is { } stream)
                    {
                        args.Response = environment.CreateWebResourceResponse(stream, 200, "OK", "Content-Type: " + mime);
                    }
                    else args.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "");
                };
                web.WebMessageReceived += OnMessage;
                web.NavigationCompleted += (_, args) => { if (!args.IsSuccess) Fail(); };
                web.ProcessFailed += (_, _) => Fail();
                UpdateBounds();
                web.Navigate(Origin + "index.html");
            }
            catch (Exception error) when (error is COMException or InvalidOperationException or DllNotFoundException or
                System.IO.IOException or NotSupportedException or TypeInitializationException)
            {
                if (s_environment?.IsFaulted == true) s_environment = null;
                if (!_disposed && generation == _generation) Fail();
            }
        }

        private void Fail()
        {
            Stop();
            status("三维场地暂不可用。当前进度可以在台面继续。");
        }

        private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            if (args.Source != Origin + "index.html") return;
            using var message = JsonDocument.Parse(args.WebMessageAsJson);
            var root = message.RootElement;
            if (!root.TryGetProperty("type", out var type)) return;
            switch (type.GetString())
            {
                case "ready":
                    _ready = true;
                    status(null);
                    SendSpace();
                    break;
                case "unavailable": Fail(); break;
                case "focus" when _visible: HasViewportFocus = true; break;
                case "blur": HasViewportFocus = false; break;
                case "release" when _visible: HasViewportFocus = false; release(); break;
                case "moved" when _visible: _moved = true; break;
                case "pose": state.Pose = root.Clone(); break;
                case "action" when _visible && root.TryGetProperty("id", out var id) && id.GetString() is { } action:
                    inspect(action, false);
                    break;
                case "crossed" when _visible && root.TryGetProperty("id", out var crossId) && crossId.GetString() is { } crossed &&
                    _space?.Rooms.Any(room => room.Bridge?.CrossActionId == crossed) == true:
                    inspect(crossed, true);
                    break;
            }
        }

        protected override Avalonia.Size ArrangeOverride(Avalonia.Size finalSize)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(UpdateBounds, Avalonia.Threading.DispatcherPriority.Background);
            return base.ArrangeOverride(finalSize);
        }

        private void UpdateBounds()
        {
            if (_controller is not null && GetClientRect(_window, out var bounds))
                _controller.Bounds = new Rectangle(0, 0, bounds.Right, bounds.Bottom);
        }

        internal void Update(PluginBoardSpace space)
        {
            _space = space;
            SendSpace();
        }

        private void SendSpace()
        {
            if (_ready && _space is not null)
                _controller?.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { Space = _space, state.Pose }, Json));
        }

        private void Stop()
        {
            _generation++;
            _ready = false;
            HasViewportFocus = _moved = false;
            var controller = _controller;
            _controller = null;
            controller?.Close();
        }

        public void Dispose()
        {
            _disposed = true;
            Stop();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetClientRect(nint window, out NativeRect rect);
    }
}

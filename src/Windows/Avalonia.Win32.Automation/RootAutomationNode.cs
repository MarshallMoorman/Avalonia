using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Automation.Peers;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Avalonia.Win32.Automation.Interop;

namespace Avalonia.Win32.Automation
{
    [GeneratedComClass]
    internal partial class RootAutomationNode : AutomationNode, IRawElementProviderFragmentRoot, IRawElementProviderHwndOverride
    {
        // Only set when the root provider is not the peer itself, which the base class references.
        private IRootProvider? _rootProvider;

        // UI Automation asks for the window's provider again while it disconnects the node, when
        // the window no longer exists.
        private IRawElementProviderSimple? _host;

        public RootAutomationNode(AutomationPeer peer)
            : base(peer)
        {
            var rootProvider = peer.GetProvider<IRootProvider>() ?? throw new AvaloniaInternalException(
                "Attempt to create RootAutomationNode from peer which does not implement IRootProvider.");

            if (!ReferenceEquals(rootProvider, peer))
                _rootProvider = rootProvider;

            rootProvider.FocusChanged += OnRootFocusChanged;
        }

        public override IRawElementProviderFragmentRoot? GetFragmentRoot() => this;
        public new IRootProvider Peer => _rootProvider ?? (IRootProvider)base.Peer;
        public IWindowBaseImpl? WindowImpl => (_rootProvider ?? TryGetPeer() as IRootProvider)?.PlatformImpl as IWindowBaseImpl;

        public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y)
        {
            if (WindowImpl is null)
                return null;

            var p = WindowImpl.PointToClient(new PixelPoint((int)x, (int)y));
            return InvokeSync(() => GetOrCreate(Peer.GetPeerFromPoint(p)));
        }

        public IRawElementProviderFragment? GetFocus()
        {
            return InvokeSync(() => GetOrCreate(Peer.GetFocus()));
        }

        public override IRawElementProviderSimple? GetHostRawElementProvider()
        {
            if (IsDisconnected)
                return _host;

            var handle = WindowImpl?.Handle?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero)
                return null;
            var hr = UiaCoreProviderApi.UiaHostProviderFromHwnd(handle, out var result);
            Marshal.ThrowExceptionForHR(hr);
            return _host = result;
        }

        public IRawElementProviderSimple? GetOverrideProviderForHwnd(IntPtr hwnd)
        {
            return InvokeSync<IRawElementProviderSimple?>(() =>
            {
                if (base.Peer is not ControlAutomationPeer { Owner: { } owner })
                    return null;

                foreach (var host in owner.GetVisualDescendants().OfType<NativeControlHost>())
                {
                    if (host.NativeControlHandle is { } handle &&
                        InteropAutomationNode.GetHostedWindow(handle.Handle) == hwnd)
                    {
                        var peer = ControlAutomationPeer.CreatePeerForElement(host)
                            .GetChildren()
                            .OfType<InteropAutomationPeer>()
                            .FirstOrDefault();
                        return GetOrCreate(peer);
                    }
                }

                return null;
            });
        }

        protected override void OnDisconnecting(AutomationPeer peer)
        {
            (_rootProvider ?? (IRootProvider)peer).FocusChanged -= OnRootFocusChanged;
            _rootProvider = null;
        }

        protected override void ForgetDetachedState()
        {
            base.ForgetDetachedState();
            _host = null;
        }

        private void OnRootFocusChanged(object? sender, EventArgs e)
        {
            RaiseFocusChanged(GetOrCreate(Peer.GetFocus()));
        }
    }
}

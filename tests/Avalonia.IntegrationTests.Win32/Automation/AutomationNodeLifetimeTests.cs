using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading.Tasks;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.Win32.Automation;
using Xunit;
using UIA = Avalonia.Win32.Automation.Interop;

namespace Avalonia.IntegrationTests.Win32.Automation;

/// <summary>
/// UI Automation holds a COM reference to each node it has handed to a client, for as long as the client
/// holds the element. These tests take such a reference themselves, in place of a client.
/// </summary>
public class AutomationNodeLifetimeTests
{
    [Fact]
    public async Task Node_Held_By_Client_Does_Not_Keep_Control_Alive()
    {
        var (control, clientReference) = CreateNodeForNewButton();

        try
        {
            await AssertCollectedAsync(control);
        }
        finally
        {
            Marshal.Release(clientReference);
        }
    }

    [Fact]
    public async Task Nodes_Held_By_Client_Do_Not_Keep_Control_Removed_From_Window_Alive()
    {
        var panel = new StackPanel();
        var window = new Window { Content = panel };
        var clientReferences = new List<IntPtr>();

        try
        {
            window.Show();
            await window.WhenLoadedAsync();

            var removed = AddContent(panel);
            Dispatcher.UIThread.RunJobs();

            // Walk the whole tree, as a client does with FindAll(TreeScope.Descendants).
            WalkTree(GetNode(window), clientReferences);
            Assert.True(clientReferences.Count > 4);

            panel.Children.Clear();
            Dispatcher.UIThread.RunJobs();

            await AssertCollectedAsync(removed);
        }
        finally
        {
            foreach (var reference in clientReferences)
                Marshal.Release(reference);
            window.Close();
        }
    }

    [Fact]
    public async Task Requests_For_Node_Of_Collected_Control_Fail_With_ElementNotAvailable()
    {
        var (control, node) = CreateNodeAndKeepIt();

        await AssertCollectedAsync(control);

        AssertElementNotAvailable(() => node.GetPropertyValue((int)UIA.UiaPropertyId.Name));
        AssertElementNotAvailable(() => node.GetPatternProvider((int)UIA.UiaPatternId.Invoke));
        AssertElementNotAvailable(() => node.Navigate(UIA.NavigateDirection.Parent));
        AssertElementNotAvailable(() => node.GetBoundingRectangle());
        AssertElementNotAvailable(() => node.SetFocus());

        // The identity of the element stays readable.
        Assert.Equal(2, node.GetRuntimeId().Length);
    }

    [Fact]
    public async Task Node_Is_Disconnected_After_Control_Leaves_Visual_Tree()
    {
        var button = new Button { Content = "Button" };
        var panel = new StackPanel { Children = { button } };
        var window = new Window { Content = panel };

        try
        {
            window.Show();
            await window.WhenLoadedAsync();

            var peer = ControlAutomationPeer.CreatePeerForElement(button);
            var node = AutomationNode.GetOrCreate(peer);
            Assert.Equal("Button", node.GetPropertyValue((int)UIA.UiaPropertyId.Name));

            panel.Children.Remove(button);

            // The node is disconnected once the dispatcher is idle, not while the tree is changing.
            Assert.Same(node, AutomationNode.GetOrCreate(peer));
            Dispatcher.UIThread.RunJobs();

            AssertElementNotAvailable(() => node.GetPropertyValue((int)UIA.UiaPropertyId.Name));

            // A control that comes back is exposed through a new node, as the same element.
            panel.Children.Add(button);
            var newNode = AutomationNode.GetOrCreate(peer);
            Assert.NotSame(node, newNode);
            Assert.Equal("Button", newNode.GetPropertyValue((int)UIA.UiaPropertyId.Name));
            Assert.Equal(node.GetRuntimeId(), newNode.GetRuntimeId());
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public async Task Node_Is_Kept_When_Control_Moves_To_Another_Parent()
    {
        var button = new Button { Content = "Button" };
        var first = new StackPanel { Children = { button } };
        var second = new StackPanel();
        var window = new Window { Content = new StackPanel { Children = { first, second } } };

        try
        {
            window.Show();
            await window.WhenLoadedAsync();

            var peer = ControlAutomationPeer.CreatePeerForElement(button);
            var node = AutomationNode.GetOrCreate(peer);

            first.Children.Remove(button);
            second.Children.Add(button);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(node, AutomationNode.GetOrCreate(peer));
            Assert.Equal("Button", node.GetPropertyValue((int)UIA.UiaPropertyId.Name));

            // The node still follows the control when it leaves the tree later.
            second.Children.Remove(button);
            Dispatcher.UIThread.RunJobs();

            AssertElementNotAvailable(() => node.GetPropertyValue((int)UIA.UiaPropertyId.Name));
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public async Task Nodes_Are_Disconnected_When_Window_Closes()
    {
        var button = new Button { Content = "Button" };
        var window = new Window { Content = button };

        window.Show();
        await window.WhenLoadedAsync();

        var root = GetNode(window);
        var node = GetNode(button);
        Assert.IsType<RootAutomationNode>(root);

        window.Close();
        Dispatcher.UIThread.RunJobs();

        AssertElementNotAvailable(() => node.GetPropertyValue((int)UIA.UiaPropertyId.Name));
        AssertElementNotAvailable(() => root.GetPropertyValue((int)UIA.UiaPropertyId.Name));
        AssertElementNotAvailable(() => ((RootAutomationNode)root).GetFocus());
    }

    [Fact]
    public async Task Nodes_Held_By_Client_Do_Not_Keep_Closed_Window_Alive()
    {
        var clientReferences = new List<IntPtr>();

        try
        {
            // The tree of a window includes the node of the window chrome, whose peer is not the peer of a
            // control and references the window.
            var window = ShowWindowWalkTreeAndClose(clientReferences);
            Assert.True(clientReferences.Count > 3);

            await AssertCollectedAsync(window);
        }
        finally
        {
            foreach (var reference in clientReferences)
                Marshal.Release(reference);
        }
    }

    private static AutomationNode GetNode(Control control)
        => AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(control));

    private static unsafe IntPtr AddClientReference(AutomationNode node)
        => (IntPtr)ComInterfaceMarshaller<UIA.IRawElementProviderSimple>.ConvertToUnmanaged(node);

    // The objects under test are created in methods of their own, so that no local of an async test keeps them alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Control, IntPtr ClientReference) CreateNodeForNewButton()
    {
        var button = new Button();
        return (new WeakReference(button), AddClientReference(GetNode(button)));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Control, AutomationNode Node) CreateNodeAndKeepIt()
    {
        var button = new Button { Content = "Button" };
        return (new WeakReference(button), GetNode(button));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ShowWindowWalkTreeAndClose(List<IntPtr> clientReferences)
    {
        var window = new Window
        {
            Content = new StackPanel
            {
                Children =
                {
                    new Button { Content = "Button" },
                    new TextBlock { Text = "Text" },
                },
            },
        };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        WalkTree(GetNode(window), clientReferences);
        window.Close();
        Dispatcher.UIThread.RunJobs();
        return new WeakReference(window);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AddContent(Panel panel)
    {
        var content = new StackPanel
        {
            Children =
            {
                new Button { Content = "Button" },
                new TextBlock { Text = "Text" },
                new CheckBox { Content = "Check" },
            },
        };

        panel.Children.Add(content);
        return new WeakReference(content);
    }

    private static void WalkTree(AutomationNode node, List<IntPtr> clientReferences)
    {
        clientReferences.Add(AddClientReference(node));

        var child = (AutomationNode?)node.Navigate(UIA.NavigateDirection.FirstChild);

        while (child is not null)
        {
            WalkTree(child, clientReferences);
            child = (AutomationNode?)child.Navigate(UIA.NavigateDirection.NextSibling);
        }
    }

    private static async Task AssertCollectedAsync(WeakReference reference)
    {
        // Layout, rendering and input may hold on to a control for a moment after it has been removed.
        for (var i = 0; i < 20 && reference.IsAlive; ++i)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.False(reference.IsAlive);
    }

    private static void AssertElementNotAvailable(Action action)
    {
        var exception = Assert.Throws<COMException>(action);
        Assert.Equal(UIA.UiaCoreTypesApi.UIA_E_ELEMENTNOTAVAILABLE, exception.HResult);
    }
}

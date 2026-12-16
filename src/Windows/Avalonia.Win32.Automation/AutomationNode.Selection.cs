using System.Collections.Generic;
using System.Linq;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using UIA = Avalonia.Win32.Automation.Interop;

namespace Avalonia.Win32.Automation
{
    internal partial class AutomationNode : UIA.ISelectionProvider, UIA.ISelectionItemProvider
    {
        bool UIA.ISelectionProvider.CanSelectMultiple() => InvokeSync<ISelectionProvider, bool>(x => x.CanSelectMultiple);

        bool UIA.ISelectionProvider.IsSelectionRequired() =>
            InvokeSync<ISelectionProvider, bool>(x => x.IsSelectionRequired);

        bool UIA.ISelectionItemProvider.GetIsSelected() => InvokeSync<ISelectionItemProvider, bool>(x => x.IsSelected);

        UIA.IRawElementProviderSimple? UIA.ISelectionItemProvider.GetSelectionContainer()
        {
            return InvokeSync<ISelectionItemProvider, AutomationNode?>(
                x => GetOrCreate(x.SelectionContainer as AutomationPeer));
        }

        UIA.IRawElementProviderSimple[] UIA.ISelectionProvider.GetSelection()
        {
            return InvokeSync<ISelectionProvider, UIA.IRawElementProviderSimple[]>(
                x => x.GetSelection().Select(peer => (UIA.IRawElementProviderSimple)GetOrCreate(peer)).ToArray());
        }

        void UIA.ISelectionItemProvider.AddToSelection() => InvokeSync<ISelectionItemProvider>(x => x.AddToSelection());

        void UIA.ISelectionItemProvider.RemoveFromSelection() =>
            InvokeSync<ISelectionItemProvider>(x => x.RemoveFromSelection());

        void UIA.ISelectionItemProvider.Select() => InvokeSync<ISelectionItemProvider>(x => x.Select());
    }
}

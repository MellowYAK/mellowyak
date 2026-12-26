// User-facing text must use translation keys only, including English. Edit language resources first.
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows;

// A check box that answers in the same way to a mouse, a key, a screen reader and Yak itself. The ordinary one changes its mark for assistive programs but does not report a click, so the choice looked made and was not kept.
class Tick : CheckBox {
    internal void Press(){OnClick();}
    protected override AutomationPeer OnCreateAutomationPeer(){return new TickPeer(this);}
}
class TickPeer : CheckBoxAutomationPeer,IToggleProvider {
    public TickPeer(Tick owner):base(owner){}
    public override object GetPattern(PatternInterface pattern){return pattern==PatternInterface.Toggle?this:base.GetPattern(pattern);}
    void IToggleProvider.Toggle(){if(!IsEnabled())throw new ElementNotEnabledException();((Tick)Owner).Press();}
    ToggleState IToggleProvider.ToggleState {get {var on=((Tick)Owner).IsChecked;return on==null?ToggleState.Indeterminate:on==true?ToggleState.On:ToggleState.Off;}}
}
// The same for one choice out of several.
class Pick : RadioButton {
    internal void Press(){OnClick();}
    protected override AutomationPeer OnCreateAutomationPeer(){return new PickPeer(this);}
}
class PickPeer : RadioButtonAutomationPeer,ISelectionItemProvider {
    public PickPeer(Pick owner):base(owner){}
    public override object GetPattern(PatternInterface pattern){return pattern==PatternInterface.SelectionItem?this:base.GetPattern(pattern);}
    // Answered at once: a choice may open a question, and the caller must not wait for it.
    void ISelectionItemProvider.Select(){if(!IsEnabled())throw new ElementNotEnabledException();var one=(Pick)Owner;one.Dispatcher.BeginInvoke(new System.Action(one.Press));}
    void ISelectionItemProvider.AddToSelection(){if(((Pick)Owner).IsChecked!=true)throw new System.InvalidOperationException();}
    void ISelectionItemProvider.RemoveFromSelection(){if(((Pick)Owner).IsChecked==true)throw new System.InvalidOperationException();}
    bool ISelectionItemProvider.IsSelected {get {return ((Pick)Owner).IsChecked==true;}}
    IRawElementProviderSimple ISelectionItemProvider.SelectionContainer {get {return null;}}
}
// Lists, sliders and fields take the text that stands before them as their name, so that a screen reader and voice control can tell them apart.
static class Names {
    internal static void From(DependencyObject root){string last="";Walk(root,ref last);}
    static void Walk(DependencyObject at,ref string last){
        foreach(object one in LogicalTreeHelper.GetChildren(at)){
            var item=one as FrameworkElement;if(item==null)continue;
            var text=item as TextBlock;if(text!=null){if(text.Text.Trim().Length>0 && text.Text.Length<120)last=text.Text.Trim();continue;}
            if(item is ComboBox || item is Slider || item is TextBox || item is PasswordBox || item is ProgressBar){
                if(last.Length>0 && AutomationProperties.GetName(item).Length==0)AutomationProperties.SetName(item,last);
                continue;
            }
            if(item is ButtonBase)continue;
            Walk(item,ref last);
        }
    }
}

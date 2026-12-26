// User-facing text must use translation keys only, including English. Edit language resources first.
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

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

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using static Murmur.Ui;

namespace Murmur;

internal sealed partial class Shell
{
    Action<Desktop.Combo?>? captureShortcut;

    void CaptureKey(KeyEventArgs ev)
    {
        var key=ev.Key switch {Key.System=>ev.SystemKey,Key.ImeProcessed=>ev.ImeProcessedKey,_=>ev.Key};
        ReadShortcut(key,Keyboard.Modifiers,ev.IsRepeat);
        ev.Handled=true;
    }

    internal void ReadShortcut(Key key,ModifierKeys modifiers,bool repeat=false)
    {
        if (captureShortcut==null || repeat) return;
        if (key==Key.Escape){captureShortcut(null);return;}
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        captureShortcut(new Desktop.Combo((uint)modifiers,(uint)KeyInterop.VirtualKeyFromKey(key)));
    }

    internal void EditShortcut()
    {
        if(IsBusy)return;
        var draft=data.Hotkey;
        var label=Note("",13,Muted);
        label.TextAlignment=TextAlignment.Center;
        var record=Btn("",null, "Record a shortcut", CanvasFill,11);
        record.Height=64;
        record.BorderThickness=new(1);
        var options=new UniformGrid{Columns=4};
        var save=ActionBtn("Save shortcut",Apply,true);
        var reset=Link("Use default",()=>SelectCombo(Desktop.Shortcuts[0]),Muted);
        reset.HorizontalAlignment=HorizontalAlignment.Left;
        var footer=Pair(reset,Row(Link("Cancel",Dismiss,Muted).Gap(right:12),save));

        void ShowMessage(string text,bool error=false)
        {
            label.Text=text;
            label.Foreground=Paint(error?Bad:Muted);
        }
        void SelectCombo(Desktop.Combo? next)
        {
            captureShortcut=null;
            if(next?.Problem() is string issue)
            {
                Redraw();
                ShowMessage(issue,true);
                return;
            }
            draft=next??draft;
            Redraw();
        }
        void Redraw()
        {
            bool listening=captureShortcut!=null;
            save.IsEnabled=!listening;
            record.Background=Paint(listening?Selected:CanvasFill);
            record.BorderBrush=Paint(listening?Accent:Line);
            record.Content=listening
                ? Row(Icon("keyboard",22,Accent),Txt("Press your shortcut…",15,Ink,true).Gap(10))
                : Row(Keys(draft.Label,true),Icon("edit",16,Muted).Gap(14));
            ShowMessage(listening ? "Press Esc to cancel." :
                draft.Modifiers==0 && draft.Key is <112 or >135 ? "This key will start dictation instead of its usual action." :
                "Click above, then press a key combination.");
            options.Children.Clear();
            // Keep related combinations together without changing saved indices.
            foreach(var preset in Desktop.Shortcuts.OrderBy(s=>s.Modifiers switch {
                3=>0,5=>1,6=>2,2=>3,1=>4,4=>5,_=>6
            }).ThenBy(s=>s.Key))
            {
                bool match=preset==draft && !listening;
                var btn=Btn(Txt(preset.Label,12.5,match?Accent:Ink,match),
                    ()=>SelectCombo(preset),preset.Label,match?Selected:ControlFill,8);
                btn.Height=34;
                if(match){btn.BorderBrush=Paint(Accent);btn.BorderThickness=new(1);}
                options.Children.Add(btn.Gap(3,3,3,3));
            }
        }
        void Apply()
        {
            if(captureShortcut!=null)return;
            var previous=data.Hotkey;
            if(desktop?.Bind(draft)==false)
            {
                ShowMessage("Shortcut unavailable. Pick another combination.",true);
                return;
            }
            var oldIndex=data.Shortcut;
            var oldCustom=data.CustomShortcut;
            int index=Array.IndexOf(Desktop.Shortcuts,draft);
            data.Shortcut=Math.Max(0,index);
            data.CustomShortcut=index<0?draft:null;
            if(!Save())
            {
                data.Shortcut=oldIndex;
                data.CustomShortcut=oldCustom;
                desktop?.Bind(previous);
                return;
            }
            Dismiss();
            Refresh();
            Notify("Shortcut saved   ·   "+Shortcut);
        }
        record.Click+=(_,_)=>
        {
            captureShortcut=captureShortcut==null?SelectCombo:null;
            Redraw();
            record.Focus();
        };
        void LostFocus(object? sender,EventArgs args)
        {
            if(captureShortcut!=null)SelectCombo(null);
        }
        Redraw();
        var contents=Col(record,label.Gap(top:8,bottom:12),Txt("Presets",13,Muted,true).Gap(bottom:4),
            options.Gap(-3,0,-3,0),Rule().Gap(top:14,bottom:12),footer);
        Modal("Global shortcut",contents,()=>{
            captureShortcut=null;
            Deactivated-=LostFocus;
        },650);
        Deactivated+=LostFocus;
    }
}

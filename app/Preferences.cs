using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Threading;
using static Murmur.Ui;

namespace Murmur;

internal sealed partial class Shell
{
    void EditHints()
    {
        var field=new TextBox{Text=data.Vocabulary,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxLength=500,Height=216,FontSize=15};
        AutomationProperties.SetName(field,"Personal dictionary");
        var count=Txt("",13,Muted);
        var save=ActionBtn("Save hints",()=>{
            string old=data.Vocabulary;
            data.Vocabulary=field.Text.Trim();
            if(Save()){Dismiss();Refresh();Notify("Spelling hints saved");}
            else data.Vocabulary=old;
        },true,"check");
        void Check()
        {
            count.Text=$"{field.Text.Length} / 500 characters";
            save.IsEnabled=field.Text.Trim()!=data.Vocabulary;
        }
        field.TextChanged+=(_,_)=>Check();
        Check();
        var panel=Col(Note("Enter names and terms, one per line. These hints are sent with every recording to your transcription provider.",14).Gap(bottom:16),
            field,Pair(count,save).Gap(top:14));
        Modal("Spelling hints",panel,width:520);
        field.Focus();
    }
    static Button Switch(string name,bool value,Action change)
    {
        var dot=Box(null,White,10);
        dot.Height=dot.Width=18;
        dot.HorizontalAlignment=value?HorizontalAlignment.Right:HorizontalAlignment.Left;
        var btn=Btn(dot,change,name+(value?" · On":" · Off"),value?Primary:"#494950",13);
        btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        btn.Padding=new(3);
        btn.Width=43;btn.Height=24;
        return btn;
    }
    void ToggleHold()
    {
        if(IsBusy)return;
        data.Hold=!data.Hold;
        if(!Save()){data.Hold=!data.Hold;return;}
        desktop?.WatchShortcut(data.Hold);
        Refresh();
    }
    void Settings()
    {
        Heading("Settings");
        void Group(string title,params FrameworkElement[] groups)
        {
            page.Children.Add(Txt(title,16,Ink,true).Gap(bottom:10));
            var body=Col();
            foreach(var item in groups)
            {
                if(body.Children.Count>0) body.Children.Add(Rule());
                body.Children.Add(item.Gap(19,12,19,12));
            }
            page.Children.Add(Box(body,Surface,16).Gap(bottom:21));
        }
        void Changed(){ Save();Refresh(); }
        bool unavailable=desktop?.Bound==false;
        Group("Recording",
            Description("Global shortcut",unavailable?"Shortcut in use. Choose another.":"Record your own shortcut or pick a preset.",
                Btn(Row(Keys(Shortcut),Icon("edit",15,Muted).Gap(10)),EditShortcut,"Edit global shortcut").Gap(0,0,4)),
            Description("Hold to talk",data.Hold?"Release the main key or mic button to finish.":"Press once to start, then again to finish.",
                Switch("Hold to talk",data.Hold,ToggleHold)),
            Description("Microphone","Test locally without sending any audio.",
                Row(Link("Test",TestInput).Gap(right:6),Select(InputName,null,PickInput))),
            Description("Spoken language","Choose the language you usually speak.",Select(LanguageName,null,PickLanguage)));
        Group("Text and privacy",
            Description("Auto-paste","Paste into the original window if it’s still active.",
                Switch("Auto-paste",data.Paste,()=>{data.Paste=!data.Paste;Changed();})),
            Description("Writing style",ModeDetail(data.Mode),Select(data.Mode.ToString(),"edit",PickMode)),
            Description("Save history","Keep the last 100 transcripts encrypted on this PC.",
                Switch("Save history",data.KeepHistory,()=>{
                    void Set(){ data.KeepHistory=!data.KeepHistory; data.History.Clear();temporary=null;Changed(); }
                    if(data.KeepHistory && data.History.Count>0)
                        Confirm("Turn off history?","This also deletes saved dictations on this PC. Usage totals are kept.","Turn off and delete",Set);
                    else Set();
                })));
        Group("Windows",
            Description("Minimize to tray","Click the tray icon to reopen Murmur.",
                Switch("Minimize to tray",data.Tray,()=>{data.Tray=!data.Tray;Changed();})),
            Description("Microphone access","Allow desktop apps to use your microphone.",Link("Windows settings  ↗",()=>Open("ms-settings:privacy-microphone"))));
        var version=typeof(Shell).Assembly.GetName().Version?.ToString(3);
        page.Children.Add(Txt($"Murmur   ·   {version}   ·   Windows "+System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture,12,Muted).Center());
    }

    void TestInput()
    {
        Recorder mic;
        try{mic=new Recorder(data.Microphone);}
        catch(UserError err){Notify(err.Message,true);return;}
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
        var meter=Box(null,"#404048",7);
        meter.Height=14;
        var level=Box(null,Accent,7);
        level.Width=0;
        level.HorizontalAlignment=HorizontalAlignment.Left;
        meter.Child=level;
        var status=Txt("Listening…",14,Ink,true);
        timer.Tick+=(_,_)=>
        {
            try
            {
                mic.Read();
                level.Width=meter.ActualWidth*mic.Level;
                status.Text=mic.Peak>.003?"Sound detected":"Listening…";
                if(mic.Seconds>=20){Dismiss();Notify(mic.Peak>.003?"Microphone test complete":"No sound detected");}
            }
            catch(UserError err){Dismiss();Notify(err.Message,true);}
        };
        Modal("Microphone test",Col(Note(InputName),meter.Gap(top:19,bottom:12),status,
            Note("Speak for a few seconds. The test ends after 20 seconds. Audio stays on this PC and is discarded.").Gap(top:12,bottom:20),
            ActionBtn("Done",Dismiss,true)),()=>{timer.Stop();mic.Dispose();});
        timer.Start();
    }
}

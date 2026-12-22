using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;
using static Murmur.Ui;

namespace Murmur;

internal sealed partial class Shell
{
    Ribbon? ribbon;
    Grid? wavePanel;
    void FitWave()
    {
        if(wavePanel!=null)wavePanel.Height=data.Active.Groq
            ? Math.Clamp(root.ActualHeight*.44-68,178,350)
            : Math.Clamp(root.ActualHeight*.44-38,205,350);
    }
    TextBlock? remainingLabel,remainingDetail;
    TextBlock? elapsed;
    Entry? temporary;
    string Shortcut => data.Hotkey.Label;
    string InputName => data.Microphone==""?"Default input":data.Microphone;
    static readonly (string Name,string Code)[] languages=
    [
        ("Auto-detect",""), ("English","en"), ("Hindi","hi"), ("Spanish","es"), ("French","fr"),
        ("German","de"), ("Arabic","ar"), ("Bengali","bn"), ("Chinese","zh"), ("Dutch","nl"),
        ("Gujarati","gu"), ("Indonesian","id"), ("Italian","it"), ("Japanese","ja"), ("Kannada","kn"),
        ("Korean","ko"), ("Malayalam","ml"), ("Marathi","mr"), ("Polish","pl"), ("Portuguese","pt"),
        ("Punjabi","pa"), ("Russian","ru"), ("Tamil","ta"), ("Telugu","te"), ("Thai","th"), ("Turkish","tr"),
        ("Ukrainian","uk"), ("Urdu","ur"), ("Vietnamese","vi")
    ];
    string LanguageName=>languages.FirstOrDefault(l=>l.Code==data.Language).Name ?? "Auto-detect";
    void PickInput()
    {
        if(IsBusy)return;
        var options=new List<(string,string)>{ ("Default input","") };
        options.AddRange(Recorder.Inputs().Select(i=>(i.Name,i.Name)));
        Choose("Microphone",options,data.Microphone,value=>{data.Microphone=value; Save();Refresh();});
    }
    void PickLanguage()
    {
        if(IsBusy)return;
        Choose("Spoken language",languages,data.Language,value=>{data.Language=value;Save();Refresh();});
    }
    void PickEngine()
    {
        if(IsBusy){Notify("Finish or cancel your recording first.");return;}
        var items=Col();
        foreach (var e in Engine.All)
        {
            var info=Row(Logo(e),Col(Txt(e.Provider,14,Ink,true),Txt(e.Label,13,Muted).Gap(top:2)).Gap(12));
            var btn=Btn(Pair(info,e==data.Active?Icon("check",20,Accent):new Border()),
                ()=>{
                    Dismiss();
                    if (data.Key(e).Length==0) {EditKey(e);return;}
                    data.Model=e.Model;Save();Refresh();
                },
                e.Label,e==data.Active?Selected:"Transparent",10);
            btn.Padding=new(10);
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            items.Children.Add(btn.Gap(bottom:4));
        }
        Modal("Transcription model",items);
    }
    void Home()
    {
        var controls=Row(Select(data.Mode.ToString(),"edit",PickMode),Select(InputName,"mic",PickInput,112).Gap(8),
            Select(LanguageName,"globe",PickLanguage,95).Gap(8));
        controls.IsEnabled=!IsBusy;
        Heading("Dictation",controls);
        var panel=new Grid();
        wavePanel=panel;
        FitWave();
        panel.Background=new RadialGradientBrush(new GradientStopCollection{
            new(Paint("#312643").Color,0),new(Paint("#211E30").Color,.49),
            new(Paint(CanvasFill).Color,1)})
            {Center=new(.5,.35),GradientOrigin=new(.5,.35),RadiusX=.5,RadiusY=.35};
        panel.RowDefinitions.Add(new());
        panel.RowDefinitions.Add(new(){Height=GridLength.Auto});
        ribbon=new Ribbon{IsHitTestVisible=false};
        ribbon.OpacityMask=new LinearGradientBrush(new GradientStopCollection{
            new(Colors.Transparent,0),new(Colors.Black,.16),new(Colors.Black,.84),new(Colors.Transparent,1)},0);
        panel.Children.Add(ribbon);
        var ready=data.Key(data.Active).Length>0;
        string title=recording!=null && desktop?.Holding==true?"Release to finish":
            recording!=null?"Finish dictation":sending?"Cancel transcription":!ready?"Set up dictation":
            data.Hold?"Hold to dictate":"Start dictation";
        var icon=recording!=null?"stop":sending?"close":"mic";
        string foreground=recording!=null?White:CanvasFill;
        bool holdButton=ready && data.Hold && !IsBusy;
        var start=Btn(Row(Icon(icon,20,foreground,2),Txt(title,15,foreground,true).Gap(9)),
            holdButton?null:()=>{if(!ready) EditKey(data.Active);else if(sending && recording==null) CancelRecording();else Toggle(IntPtr.Zero);},
            title,recording!=null?"#DB3E62":Ink,26).Center();
        start.Height=49;
        start.Padding=new(25,0,25,0);
        if(holdButton)
        {
            start.PreviewMouseLeftButtonDown+=(_,ev)=>{
                ev.Handled=true;
                StartHold(IntPtr.Zero,SystemParameters.SwapButtons?2:1);
            };
        }
        start.PreviewKeyDown+=(_,ev)=>{
            if(ev.Key is not (Key.Space or Key.Enter))return;
            if(ev.IsRepeat){ev.Handled=true;return;}
            if(!holdButton)return;
            ev.Handled=true;
            StartHold(IntPtr.Zero,KeyInterop.VirtualKeyFromKey(ev.Key));
        };
        FrameworkElement hint;
        if(recording!=null)
        {
            elapsed=Txt("Listening    0:00 / 12:00",13,Ink,true);
            hint=Row(elapsed,Link("Cancel",CancelRecording,Muted).Gap(10));
        }
        else if(sending)hint=Txt("Transcribing…",13,Muted);
        else if(!ready)hint=Txt("Connect your Groq or OpenAI key",13.5,Muted);
        else if(desktop?.Bound==false)hint=Link("Choose an available shortcut",EditShortcut);
        else
        {
            var shortcut=Btn(Row(Txt("Shortcut",13,Muted).Gap(right:3),Keys(Shortcut)),EditShortcut,"Edit shortcut");
            var mode=Switch("Hold to talk",data.Hold,ToggleHold);
            mode.LayoutTransform=new ScaleTransform(.78,.78);
            hint=Row(shortcut,Txt("·",14,Subtle).Gap(11,0,11),Txt("Hold to talk",13,Muted),mode.Gap(8));
        }
        hint.Height=28;
        var actions=Col(start,hint.Center().Gap(top:10)).Gap(top:5,bottom:10);
        if(!IsBusy && dictationError!=null)
            actions.Children.Add(Note(dictationError,13,Bad).Center().Gap(top:6));
        Grid.SetRow(actions,1);
        panel.Children.Add(actions);
        page.Children.Add(panel);
        if(data.Active.Groq)page.Children.Add(GroqBars().Gap(top:7));
        var daily=new Daily();
        foreach(var e in Engine.All.DistinctBy(x=>x.Provider)) daily.Add(data.Day(DateTime.Today,e.Provider));
        var stats=new Grid();
        void Metric(string name,TextBlock value)
        {
            var group=Col(value,Txt(name,14,Muted).Gap(top:5));
            var btn=Btn(group,()=>Navigate("Usage"),"View usage • "+name);
            btn.HorizontalContentAlignment=HorizontalAlignment.Left;
            btn.Padding=new(0,6,0,6);
            Grid.SetColumn(btn,stats.ColumnDefinitions.Count);
            stats.ColumnDefinitions.Add(new());
            stats.Children.Add(btn);
        }
        Metric("Words today",Txt(daily.Words.ToString("N0"),23,Ink,true));
        Metric("Dictations today",Txt(daily.Requests.ToString("N0"),23,Ink,true));
        Metric("Time today",Txt(TimeLabel(daily.Seconds),23,Ink,true));
        remainingLabel=Txt("—",23,Ink,true);
        Metric("Requests left",remainingLabel);
        UpdateRemaining();
        page.Children.Add(stats.Gap(top:data.Active.Groq?13:18,bottom:19));
        page.Children.Add(Rule());
        var all=Btn(Row(Txt("View all",14,Muted),Icon("right",14,Muted).Gap(4)),
            ()=>Navigate("History"),"View all history");
        all.Padding=new(8,6,0,6);
        UIElement extra=!data.KeepHistory?Link("History is off",()=>Navigate("Settings")):
            data.History.Count>0?all:new Border();
        page.Children.Add(Pair(Txt(data.KeepHistory?"Recent dictations":"Latest dictation",20,Ink,true),extra).Gap(top:24,bottom:7));
        var recent=Col();
        recent.IsEnabled=!IsBusy;
        if (temporary!=null) recent.Children.Add(Transcript(temporary));
        else if (data.History.Count>0) foreach(var entry in data.History.Take(3)) recent.Children.Add(Transcript(entry));
        else recent.Children.Add(EmptyHome());
        page.Children.Add(recent);
    }
    static string TimeLabel(double seconds)
    {
        int rounded=(int)Math.Round(seconds);
        return rounded>=3600?$"{rounded/3600}h {(rounded/60)%60}m":$"{rounded/60}m {rounded%60:00}s";
    }

    FrameworkElement EmptyHome()
    {
        var text=!data.KeepHistory ? (section=="History"?"History is turned off.":"Your next transcript will appear here until you quit.") :
            "Your dictations will appear here.";
        var empty=Col(Icon("wave",26,Subtle,1.65),Txt(text,14,Muted).Center().Gap(top:10)).Center();
        if(data.Key(data.Active).Length==0)
            empty.Children.Add(Btn(Row(Txt(data.Hold?"Hold":"Press",13,Muted).Gap(right:3),Keys(Shortcut),
                Txt("to dictate in any app",13,Muted).Gap(6)),EditShortcut,"Edit shortcut").Center().Gap(top:9));
        return empty.Gap(top:20,bottom:7);
    }
    FrameworkElement Transcript(Entry entry)
    {
        var time=entry.At.LocalDateTime;
        string date=(time.Date==DateTime.Today?"Today":time.ToString("MMM d"))+time.ToString("  ·  h:mm tt");
        var buttons=Row();
        void Tool(string name,string icon,Action action)
        {
            var btn=Btn(Icon(icon,17,Muted),action,name);
            btn.Width=btn.Height=32;
            buttons.Children.Add(btn);
        }
        Tool("Copy transcript","copy",async ()=>{
            try { Notify(await Desktop.Deliver(entry.Text,IntPtr.Zero)); }
            catch(UserError err){Notify(err.Message,true);}
        });
        Tool("Delete transcript","trash",()=>Confirm("Delete this dictation?","Usage totals will stay the same.","Delete",()=>{
            if(entry==temporary)temporary=null;
            else data.History.Remove(entry);
            Save();Refresh();
        }));
        var body=Note(entry.Text,15.5,Ink);
        body.MaxHeight=section=="History"?210:70;
        body.TextTrimming=TextTrimming.CharacterEllipsis;
        var read=Btn(body,()=>ShowEntry(entry),"Read full text");
        read.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var style=entry.Mode is null ? "" : "   ·   "+entry.Mode;
        var meta=Txt($"{date}   ·   {entry.Provider}{style}   ·   {entry.Words} words   ·   {TimeLabel(entry.Seconds)}",13,Muted);
        buttons.VerticalAlignment=VerticalAlignment.Top;
        var entryRow=Pair(Col(read,meta.Gap(top:7)).Gap(right:18),buttons);
        return Col(entryRow.Gap(top:16,bottom:18),Rule());
    }
    void ShowEntry(Entry entry)
    {
        var text=new TextBox{Text=entry.Text,TextWrapping=TextWrapping.Wrap,IsReadOnly=true,MaxHeight=320,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        Modal("Dictation",Col(text,ActionBtn("Copy text",async ()=>{
            try {Notify(await Desktop.Deliver(entry.Text,IntPtr.Zero));Dismiss();}catch(UserError err){Notify(err.Message,true);}
        },true,"copy").Gap(top:16)),width:580);
    }
    void History()
    {
        var clear=Link("Clear history",()=>Confirm("Clear saved history?","All saved dictations on this PC will be removed. Usage totals will stay the same.","Clear history",()=>{
            data.History.Clear();Save();Refresh();
        }),Bad);
        if(data.History.Count==0)
        {
            Heading("History");
            page.Children.Add(EmptyHome().Gap(top:88));
            if(!data.KeepHistory)page.Children.Add(Link("Enable history in Settings",()=>Navigate("Settings")).Center().Gap(top:12));
            return;
        }
        var search=new TextBox{ToolTip="Search transcripts",Width=235,MaxLength=120};
        AutomationProperties.SetName(search,"Search transcripts");
        var placeholder=Txt("Search transcripts",14,Subtle).Gap(15);
        placeholder.IsHitTestVisible=false;
        var field=new Grid();
        field.Children.Add(search);
        field.Children.Add(placeholder);
        var list=Col();
        void Filter()
        {
            placeholder.Visibility=search.Text.Length==0 ? Visibility.Visible : Visibility.Hidden;
            list.Children.Clear();
            foreach(var item in data.History.Where(i=>i.Text.Contains(search.Text,StringComparison.CurrentCultureIgnoreCase)))
                list.Children.Add(Transcript(item));
            if(list.Children.Count==0) list.Children.Add(Txt("No matches",14,Muted).Center().Gap(top:22));
        }
        search.TextChanged+=(_,_)=>Filter();
        Heading("History",field);
        page.Children.Add(list);
        clear.HorizontalAlignment=HorizontalAlignment.Right;
        page.Children.Add(clear.Gap(top:16));
        Filter();
    }
}

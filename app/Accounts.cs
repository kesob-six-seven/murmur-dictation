using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using static Murmur.Ui;

namespace Murmur;

internal sealed partial class Shell
{
    static Grid Description(string title,string detail,FrameworkElement control)
    {
        var labels=Col(Txt(title,14,Ink,true),Note(detail).Gap(top:3)).Gap(right:18);
        labels.VerticalAlignment=control.VerticalAlignment=VerticalAlignment.Center;
        return Pair(labels,control);
    }
    void ApiKeys()
    {
        Heading("API keys",Select(data.Active.Provider,"wave",PickEngine));
        page.Children.Add(Note("Murmur sends each recording directly to the selected provider for transcription. Your provider may charge for usage.",14).Gap(bottom:22));
        foreach(var provider in Engine.All.DistinctBy(x=>x.Provider))
        {
            var selected=provider.Provider==data.Active.Provider;
            var e=selected?data.Active:provider;
            var has=data.Key(e).Length>0;
            var label=Row(Logo(e,44),Col(Txt(e.Provider,17,Ink,true),
                Txt(has?"Key saved":"No key saved",13,has?Good:Muted).Gap(top:3)).Gap(12));
            var actions=Row();
            if (has) actions.Children.Add(Link("Remove",()=>Confirm("Remove "+e.Provider+" key?",
                "You’ll need to enter a new key to use this provider again.","Remove key",()=>{
                    data.SetKey(e,""); Save(); Refresh();
                }),Bad).Gap(right:8));
            actions.Children.Add(ActionBtn(has?"Replace key":"Add key",()=>EditKey(e),!has,"key"));
            var use=selected?Link("Change model",PickEngine):Link("Use "+e.Provider,()=>{
                if(!has)EditKey(e);
                else{data.Model=e.Model;Save();Refresh();}
            });
            var body=Col(Pair(label,actions),Rule().Gap(top:16,bottom:12),
                Pair(Txt((selected?"Active   ·   ":"")+e.Label,13,selected?Accent:Muted,selected),use));
            page.Children.Add(Box(body,Surface,16,null,20).Gap(bottom:16));
        }
        page.Children.Add(Row(Icon("lock",15,Muted),Txt("Keys are encrypted for this Windows account.",13,Muted).Gap(7)).Gap(2,4));
    }
    internal void EditKey(Engine provider)
    {
        var e=provider;
        var picker=Row();
        var key=new PasswordBox { MaxLength=640,PasswordChar='●',FontSize=15 };
        AutomationProperties.SetName(key,"API key");
        var info=Note("",13,Muted);
        var check=Note("",13,Good);
        check.Visibility=Visibility.Collapsed;
        var link=Link("Get an API key  ↗",()=>Open(e.KeysUrl));
        var token=new CancellationTokenSource();
        var verify=ActionBtn("Test key",async ()=>
        {
            string value=key.Password.Trim();
            if(value.Length==0) value=data.Key(e);
            if(value.Length==0){Notify("Paste an API key first.",true);return;}
            string before=key.Password;
            var tested=e;
            check.Text="Checking model access…";
            check.Visibility=Visibility.Visible;check.Foreground=Paint(Muted);
            string result;
            bool ok=false;
            try
            {
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                await Transcriber.Live.Verify(tested,value,timeout.Token);
                result="Connected to "+tested.Label+".";
                ok=true;
            }
            catch(UserError err){result=err.Message;}
            catch{result="Connection failed. Check your network or try again.";}
            if (token.IsCancellationRequested || tested!=e || key.Password!=before) return;
            check.Visibility=Visibility.Visible;
            check.Text=result;
            check.Foreground=Paint(ok?Good:Bad);
        });
        var save=ActionBtn("Save and use",()=>
        {
            var value=key.Password.Trim();
            if(value.Length==0) value=data.Key(e);
            try { Transcriber.Validate(e,value); }
            catch(UserError err){ Notify(err.Message,true);return; }
            var oldKey=data.Key(e);
            var oldModel=data.Model;
            var oldLimits=new Dictionary<string,Limit>(data.Limits);
            data.SetKey(e,value); data.Model=e.Model;
            if (!Save()){data.SetKey(e,oldKey);data.Model=oldModel;data.Limits=oldLimits;return;}
            Dismiss(); Refresh(); Notify(e.Provider+" key saved");
        },true);
        void Options()
        {
            picker.Children.Clear();
            foreach(var item in Engine.All.DistinctBy(x=>x.Provider))
            {
                var choice=item.Provider==data.Active.Provider?data.Active:item;
                bool current=choice.Provider==e.Provider;
                var btn=Btn(Row(Logo(choice,32),Txt(choice.Provider,14,current?Accent:Ink,true).Gap(8)),
                    ()=>{if(current)return;e=choice;key.Clear();check.Visibility=Visibility.Collapsed;Options();key.Focus();},
                    choice.Provider,current?Selected:ControlFill,12);
                btn.BorderBrush=Paint(current?Accent:ControlFill);btn.BorderThickness=new(1);
                btn.Padding=new(16,10,16,10);btn.Width=199;
                picker.Children.Add(btn.Gap(right:choice.Groq?12:0));
            }
            info.Text=data.Key(e).Length>0?"A key is saved. Leave this field blank to keep it.":"Paste your "+e.Provider+" API key.";
        }
        Options();
        key.PasswordChanged+=(_,_)=>check.Visibility=Visibility.Collapsed;
        verify.HorizontalAlignment=HorizontalAlignment.Left;
        var actions=Pair(verify,save);
        var body=Col(picker,Pair(Txt("API key",14,Ink,true),link).Gap(top:18,bottom:6),key,
            info.Gap(top:7),check.Gap(top:10),Note("Keys are encrypted on this PC. Audio and spelling hints go to your selected provider. API charges may apply.").Gap(top:17),
            actions.Gap(top:22));
        Modal("Connect a provider",body,()=>{token.Cancel();token.Dispose();key.Clear();},460);
        key.Focus();
    }

    void UpdateRemaining()
    {
        if(remainingLabel==null)return;
        var e=data.Active;
        var limit=data.Limits.GetValueOrDefault(e.Model);
        var current=limit?.Current(DateTimeOffset.Now)==true;
        remainingLabel.Text=current ? limit!.Left!.Value.ToString("N0") : "—";
        string detail;
        if (data.Key(e).Length==0) detail="Connect a key and dictate to see the provider’s remaining requests.";
        else if(limit==null) detail="Your first dictation will check for request limits.";
        else if(limit.Left==null) detail="The last response did not include a remaining request count.";
        else if(!current) detail=$"Last report showed {limit.Left:N0} left at {limit.Seen.LocalDateTime:MMM d, h:mm tt}. Dictate again for a fresh count.";
        else
        {
            string total=limit.Total.HasValue?$" of {limit.Total:N0}":"";
            string reset=limit.Resets.HasValue?$"   ·   Resets {limit.Resets.Value.LocalDateTime:MMM d, h:mm:ss tt}":"";
            detail=$"{limit.Left:N0}{total} remaining   ·   Checked {limit.Seen.LocalDateTime:h:mm:ss tt}"+reset;
        }
        remainingLabel.ToolTip=e.Provider+" · "+detail;
        if(remainingDetail!=null) remainingDetail.Text=detail;
    }

    void Usage()
    {
        var e=data.Active;
        Heading("Usage",Select(e.Provider,"wave",PickEngine));
        remainingLabel=Txt("—",35,Ink,true);
        remainingDetail=Note("");
        var info=Col(Pair(Row(Logo(e),Col(Txt(e.Provider,16,Ink,true),Txt(e.Label,13,Muted)).Gap(10)),
            Link("Provider dashboard  ↗",()=>Open(e.UsageUrl))),
            Txt(e.Groq?"Daily requests left":"Requests left in this window",14,Muted).Gap(top:20),
            remainingLabel,remainingDetail.Gap(top:3));
        page.Children.Add(Box(info,Surface,16,null,21));
        UpdateRemaining();
        page.Children.Add(Note("These limits come from transcription responses. Your provider’s dashboard shows billing and any separate audio limits.").Gap(2,10,2,22));
        var now=DateTime.Today;
        var month=data.Month(now,e.Provider);
        int budget=data.MonthlyMinutes.GetValueOrDefault(e.Provider);
        var body=Col(Pair(Txt(now.ToString("MMMM yyyy")+"   ·   "+e.Provider,17,Ink,true),
            Link(budget>0?"Edit budget":"Set a budget",Budget)));
        var values=new Grid();
        void AddValue(string label,string value)
        {
            var col=Col(Txt(label,13,Muted),Txt(value,21,Ink,true).Gap(top:4));
            Grid.SetColumn(col,values.ColumnDefinitions.Count);
            values.ColumnDefinitions.Add(new());
            values.Children.Add(col);
        }
        AddValue("Audio sent",TimeLabel(month.Seconds));
        AddValue("Words",month.Words.ToString("N0"));
        AddValue("Successful requests",month.Requests.ToString("N0"));
        body.Children.Add(values.Gap(top:17,bottom:16));
        body.Children.Add(Rule());
        if(budget>0)
        {
            string left=TimeLabel(Math.Max(0,budget*60-month.Seconds));
            body.Children.Add(Pair(Txt("Monthly audio budget",14,Ink,true),
                Txt($"{left} left of {budget:N0} min",14,Accent,true)).Gap(top:17));
            var bar=Box(null,Selected,5);
            bar.Height=9;
            var fill=Box(null,Accent,5);
            fill.HorizontalAlignment=HorizontalAlignment.Left;
            bar.Child=fill;
            bar.SizeChanged+=(_,_)=>fill.Width=bar.ActualWidth*Math.Clamp(month.Seconds/(budget*60),0,1);
            body.Children.Add(bar.Gap(top:12,bottom:8));
        }
        body.Children.Add(Note("This PC only. The optional minutes budget tracks successful dictations. It won’t stop recording or change your provider’s plan.").Gap(top:10));
        page.Children.Add(Box(body,Surface,16,null,21));
    }
    void Budget()
    {
        var provider=data.Active.Provider;
        int budget=data.MonthlyMinutes.GetValueOrDefault(provider);
        var field=new TextBox{Text=budget>0?budget.ToString():"",MaxLength=5};
        AutomationProperties.SetName(field,"Minutes");
        var save=ActionBtn("Save budget",()=>{
            if(!int.TryParse(field.Text,out int minutes) || minutes<=0 || minutes>99999)
            {Notify("Enter between 1 and 99,999 minutes.",true);return;}
            data.MonthlyMinutes[provider]=minutes;
            Save();Dismiss();Refresh();
        },true);
        var clear=Link("Remove",()=>{data.MonthlyMinutes.Remove(provider);Save();Dismiss();Refresh();},Bad);
        clear.Visibility=budget>0?Visibility.Visible:Visibility.Hidden;
        clear.HorizontalAlignment=HorizontalAlignment.Left;
        Modal("Monthly minutes",Col(Note("Track how many minutes you have left for "+provider+" on this PC. The counter resets on the first day of each month."),
            field.Gap(top:14,bottom:18),Pair(clear,save)));
        field.Focus();field.SelectAll();
    }
}

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static Murmur.Ui;

namespace Murmur;

internal sealed partial class Shell
{
    static string ModeDetail(WritingMode mode) => mode switch
    {
        WritingMode.Clean=>"Remove English filler words and turn “new line” and “new paragraph” into line breaks.",
        WritingMode.Notes=>"Clean up the transcript and put each sentence on a separate bullet.",
        _=>"Keep the words and punctuation returned by your provider."
    };

    internal void PickMode()
    {
        if(IsBusy)return;
        var contents=Col();
        foreach(var mode in Enum.GetValues<WritingMode>())
        {
            bool current=data.Mode==mode;
            var row=Col(Txt(mode.ToString(),15,current?Accent:Ink,true),Note(ModeDetail(mode)).Gap(top:4));
            var button=Btn(Pair(row.Gap(right:16),current?Icon("check",18,Accent):new Border()),()=>{
                var previous=data.WritingStyle;
                data.WritingStyle=mode;
                if(!Save()){data.WritingStyle=previous;return;}
                Dismiss();Refresh();
            },mode.ToString(),current?Selected:"Transparent",12);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Padding=new(14,12,14,12);
            contents.Children.Add(button.Gap(bottom:4));
        }
        contents.Children.Add(Rule().Gap(top:10,bottom:14));
        contents.Children.Add(Note("Styles run on this PC. Your corrections and snippets work in every style."));
        Modal("Writing style",contents,width:462);
    }

    void PhrasePage(bool snippet)
    {
        var list=snippet?data.Snippets:data.Corrections;
        string add=snippet?"Add snippet":"Add correction";
        var actions=Row();
        if(!snippet)actions.Children.Add(Link("Spelling hints",EditHints,Muted).Gap(right:12));
        actions.Children.Add(ActionBtn(add,()=>EditPhrase(snippet),true,"plus"));
        Heading(snippet?"Snippets":"Dictionary",actions);
        page.Children.Add(Note(snippet
            ?"Say a short phrase to insert a longer piece of text."
            :"Replace common transcription mistakes with your preferred spelling.",15).Gap(bottom:22));
        if(list.Count==0)
        {
            var example=snippet?"“My sign-off”":"“open eye”";
            var output=snippet?"Best regards,\nAlex":"OpenAI";
            var preview=Row(Txt(example,16,Muted),Icon("right",16,Subtle).Gap(18,0,18),Txt(output,16,Ink,true)).Center();
            var exampleBox=Box(Col(Txt("Example",13,Subtle,true).Center().Gap(bottom:16),preview),Surface,16,null,30);
            page.Children.Add(exampleBox);
        }
        else
        {
            foreach(var phrase in list.OrderBy(p=>p.Spoken,StringComparer.CurrentCultureIgnoreCase))
            {
                var edit=Btn(Icon("edit",17,Muted),()=>EditPhrase(snippet,phrase),"Edit "+phrase.Spoken);
                var remove=Btn(Icon("trash",17,Muted),()=>Confirm(snippet?"Delete snippet?":"Delete correction?",
                    $"“{phrase.Spoken}” will no longer be replaced.","Delete",()=>{
                        int i=list.IndexOf(phrase);
                        if(i<0)return;
                        list.RemoveAt(i);
                        if(!Save())list.Insert(i,phrase);
                        Refresh();
                    }),"Delete "+phrase.Spoken);
                edit.Width=edit.Height=remove.Width=remove.Height=34;
                var trigger=Txt(phrase.Spoken,15,Ink,true);
                var output=Note(phrase.Written,14);
                output.MaxHeight=64;
                output.TextTrimming=TextTrimming.CharacterEllipsis;
                var entry=Btn(Col(trigger,output.Gap(top:5)),()=>EditPhrase(snippet,phrase),"Open "+phrase.Spoken);
                entry.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                page.Children.Add(Rule());
                page.Children.Add(Pair(entry.Gap(right:12),Row(edit,remove)).Gap(top:15,bottom:15));
            }
            page.Children.Add(Rule());
        }
        var privacy=Note(snippet?"Murmur expands snippets locally. Say the trigger by itself to insert the exact saved text."
            :"Corrections happen locally. Use spelling hints to help your provider recognize names and terms.",13);
        page.Children.Add(privacy.Gap(top:16));
        if(list.Count>0)
        {
            var test=Link("Try a phrase",PreviewPhrase);
            test.HorizontalAlignment=HorizontalAlignment.Left;
            page.Children.Add(test.Gap(top:11));
        }
    }

    internal void EditPhrase(bool snippet,Phrase? original=null)
    {
        string name=snippet?"snippet":"correction";
        var list=snippet?data.Snippets:data.Corrections;
        var spoken=new TextBox{Text=original?.Spoken??"",MaxLength=90};
        var written=new TextBox{Text=original?.Written??"",MaxLength=snippet?3000:180,AcceptsReturn=snippet,
            TextWrapping=TextWrapping.Wrap,MinHeight=snippet?118:42,MaxHeight=220,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var first=snippet?"Spoken trigger":"Heard as";
        var second=snippet?"Insert this text":"Write as";
        AutomationProperties.SetName(spoken,first);
        AutomationProperties.SetName(written,second);
        var error=Note("",13,Bad);
        error.Visibility=Visibility.Collapsed;
        void Problem(string message){error.Text=message;error.Visibility=Visibility.Visible;}
        var save=ActionBtn(original==null?"Add "+name:"Save changes",()=>{
            var key=Writing.Normalize(spoken.Text);
            var value=written.Text.Trim();
            if(key.Length==0 || value.Length==0){Problem("Enter both the spoken phrase and the replacement.");return;}
            if(data.Corrections.Concat(data.Snippets).Any(p=>!ReferenceEquals(p,original) &&
                string.Equals(p.Spoken,key,StringComparison.OrdinalIgnoreCase)))
            {Problem("That phrase already exists in Dictionary or Snippets.");return;}
            var next=new Phrase(key,value);
            int index=original==null?-1:list.IndexOf(original);
            if(index<0)list.Add(next);else list[index]=next;
            if(!Save())
            {
                if(index<0)list.Remove(next);else list[index]=original!;
                return;
            }
            Dismiss();Refresh();
        },true);
        var buttons=Row(Link("Cancel",Dismiss,Muted).Gap(right:12),save);
        buttons.HorizontalAlignment=HorizontalAlignment.Right;
        Modal((original==null?"Add ":"Edit ")+name,Col(
            Txt(first,14,Ink,true),spoken.Gap(top:7,bottom:16),
            Txt(second,14,Ink,true),written.Gap(top:7),
            Note("Matches whole phrases, ignoring capitalization.").Gap(top:10),
            error.Gap(top:8),buttons.Gap(top:20)),width:475);
        spoken.Focus();
    }
    void PreviewPhrase()
    {
        var sample=new TextBox{MaxLength=500,TextWrapping=TextWrapping.Wrap,MaxHeight=100};
        AutomationProperties.SetName(sample,"Sample dictation");
        var output=Note("Type a phrase to see the result.",14,Muted);
        sample.TextChanged+=(_,_)=>{
            try
            {
                output.Text=string.IsNullOrWhiteSpace(sample.Text)?"Type a phrase to see the result.":Writing.Apply(data,sample.Text);
                output.Foreground=Paint(Ink);
            }
            catch(UserError ex){output.Text=ex.Message;}
        };
        var view=new ScrollViewer{Content=output,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=175};
        Modal("Try a phrase",Col(Txt("Sample dictation",14,Ink,true),sample.Gap(top:7,bottom:17),
            Txt("Result   ·   "+data.Mode,14,Ink,true),Box(view,CanvasFill,10,null,15).Gap(top:7),
            Note("Local preview only. Nothing is sent, saved or pasted.").Gap(top:12)),width:475);
        sample.Focus();
    }
}

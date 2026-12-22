using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static Murmur.Ui;

namespace Murmur;

internal sealed partial class Shell
{
    Action<DateTimeOffset>? refreshGroqBars;

    FrameworkElement GroqBars()
    {
        var title=Row(Txt("Groq audio",14,Ink,true),Txt("·   Estimated on this PC",13,Muted).Gap(9));
        var edit=Link("Edit limits",EditGroqLimits);
        edit.IsEnabled=!IsBusy;
        edit.Padding=new(7,5,0,5);
        var rows=new Grid();
        rows.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        rows.ColumnDefinitions.Add(new());
        rows.ColumnDefinitions.Add(new(){Width=GridLength.Auto});

        Action<AudioBalance> AddMeter(string label)
        {
            int row=rows.RowDefinitions.Count;
            rows.RowDefinitions.Add(new(){Height=GridLength.Auto});
            void Place(FrameworkElement item,int column)
            {
                Grid.SetRow(item,row);
                Grid.SetColumn(item,column);
                rows.Children.Add(item);
            }
            Place(Txt(label,13.5,Muted).Gap(top:5,bottom:5),0);
            var fill=Box(null,Primary,4);
            fill.HorizontalAlignment=HorizontalAlignment.Left;
            var track=Box(fill,ControlFill,4);
            track.Height=7;
            track.VerticalAlignment=VerticalAlignment.Center;
            Place(track.Gap(20,0,20),1);
            var left=Txt("",13.5,Accent,true);
            var total=Txt("",13,Muted);
            var amount=Row(left,total.Gap(5));
            amount.HorizontalAlignment=HorizontalAlignment.Right;
            Place(amount,2);

            double fraction=0;
            void Resize()=>fill.Width=track.ActualWidth*fraction;
            track.SizeChanged+=(_,_)=>Resize();
            return balance=>{
                fraction=balance.Fraction;
                Resize();
                left.Text=balance.Label;
                total.Text=$"of {balance.Minutes:N0} min";
                track.ToolTip=$"{TimeLabel(balance.UsedSeconds)} used in the {label.ToLowerInvariant()}";
                AutomationProperties.SetName(left,$"Groq audio, {label}, {left.Text} {total.Text}");
            };
        }
        var hour=AddMeter("Last hour");
        var day=AddMeter("Last 24 hours");
        refreshGroqBars=now=>{
            var remaining=data.GroqRemaining(now);
            hour(remaining.Hour);
            day(remaining.Day);
        };
        refreshGroqBars(DateTimeOffset.Now);
        return Col(Pair(title,edit),rows.Gap(top:3));
    }

    void EditGroqLimits()
    {
        var limits=data.GroqLimits;
        static TextBox Field(string name,int value)
        {
            var field=new TextBox{Text=value.ToString(),MaxLength=7};
            AutomationProperties.SetName(field,name);
            return field;
        }
        var hour=Field("Minutes per hour",limits.HourMinutes);
        var day=Field("Minutes per day",limits.DayMinutes);
        var fields=new Grid();
        fields.ColumnDefinitions.Add(new());
        fields.ColumnDefinitions.Add(new());
        fields.Children.Add(Col(Txt("Minutes per hour",14,Ink,true),hour.Gap(top:7)).Gap(right:7));
        var dayField=Col(Txt("Minutes per day",14,Ink,true),day.Gap(top:7)).Gap(7);
        Grid.SetColumn(dayField,1);
        fields.Children.Add(dayField);
        var error=Note("Enter a positive whole number of minutes in each field.",13,Bad).Gap(top:8);
        error.Visibility=Visibility.Collapsed;
        hour.TextChanged+=(_,_)=>error.Visibility=Visibility.Collapsed;
        day.TextChanged+=(_,_)=>error.Visibility=Visibility.Collapsed;

        var reset=Link("Use free limits",()=>{
            var defaults=new GroqLimits();
            hour.Text=defaults.HourMinutes.ToString();
            day.Text=defaults.DayMinutes.ToString();
        });
        reset.HorizontalAlignment=HorizontalAlignment.Left;
        var save=ActionBtn("Save limits",()=>{
            if(!int.TryParse(hour.Text,out int h) || h<=0 || !int.TryParse(day.Text,out int d) || d<=0)
            {
                error.Visibility=Visibility.Visible;
                return;
            }
            data.GroqLimits=new(h,d);
            if(!Save()){data.GroqLimits=limits;return;}
            Dismiss();
            refreshGroqBars?.Invoke(DateTimeOffset.Now);
        },true);
        var link=Link("Check your Groq limits  ↗",()=>Open(data.Active.UsageUrl));
        link.HorizontalAlignment=HorizontalAlignment.Left;
        link.Padding=new(0,5,7,5);
        Modal("Groq audio limits",Col(
            Note("Match these minutes to your plan. If Groq lists seconds, divide by 60. Changes only affect Murmur’s estimates."),
            link.Gap(top:2,bottom:15),fields,error,
            Note("Murmur combines successful Groq dictations across all keys and Whisper models on this PC. Activity in other apps or on other devices won’t appear here.").Gap(top:15),
            Pair(reset,save).Gap(top:20)));
        hour.Focus();
        hour.SelectAll();
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Shapes;
using Path=System.Windows.Shapes.Path;

namespace Murmur;

internal static class Ui
{
    public const string Ink="#F5F5F8", Muted="#ACACB7", Subtle="#92929F", Line="#333339",
        Accent="#B7A5FF", Selected="#3A3251", White="#FFFFFF", Bad="#FF8994", Good="#63D9AE",
        CanvasFill="#161619", SidebarFill="#1F1F23", Surface="#212125",
        ControlFill="#323238", Sheet="#27272C", Primary="#8E78F5";
    public static readonly FontFamily Face=new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Display=new("Segoe UI Variable Display, Segoe UI");
    static readonly Dictionary<string,SolidColorBrush> palette=new();
    public static SolidColorBrush Paint(string value)
    {
        if (!palette.TryGetValue(value,out var brush))
        {
            brush=new((Color)ColorConverter.ConvertFromString(value));
            brush.Freeze();
            palette.Add(value,brush);
        }
        return brush;
    }
    public static TextBlock Txt(string value,double size=14,string color=Ink,bool strong=false)
        => new() { Text=value, Foreground=Paint(color), FontSize=size, FontFamily=size>=20?Display:Face,
            FontWeight= strong ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis };
    public static TextBlock Note(string text,double size=13,string color=Muted)
    {
        var label=Txt(text,size,color);
        label.TextWrapping=TextWrapping.Wrap;
        label.LineHeight=size*1.5;
        label.TextTrimming=TextTrimming.None;
        return label;
    }
    public static T Gap<T>(this T el,double left=0,double top=0,double right=0,double bottom=0) where T:FrameworkElement
    {
        el.Margin=new Thickness(left,top,right,bottom);
        return el;
    }
    public static T Center<T>(this T el) where T:FrameworkElement
    {
        el.HorizontalAlignment=HorizontalAlignment.Center;
        return el;
    }
    public static StackPanel Row(params UIElement[] items)
    {
        var row=new StackPanel { Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center };
        foreach(var item in items) row.Children.Add(item);
        return row;
    }
    public static StackPanel Col(params UIElement[] items)
    {
        var col=new StackPanel();
        foreach(var item in items) col.Children.Add(item);
        return col;
    }
    public static Grid Pair(UIElement left, UIElement right)
    {
        var g=new Grid();
        g.ColumnDefinitions.Add(new());
        g.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        g.Children.Add(left);
        Grid.SetColumn(right,1);
        g.Children.Add(right);
        return g;
    }
    public static Border Box(UIElement? content,string fill=Surface,double radius=12,string? border=null,double padding=0)
        => new() { Child=content, CornerRadius=new(radius), Background=Paint(fill),
            BorderBrush=border==null?null:Paint(border),BorderThickness=new(border==null?0:1),Padding=new(padding) };
    public static Border Rule()=> new(){Height=1,Background=Paint(Line)};
    public static Button Btn(object content,Action? action,string? tip=null,string fill="Transparent",double radius=9)
    {
        var btn=new Button { Content=content, Background=Paint(fill),Tag=new CornerRadius(radius),ToolTip=tip };
        if(tip!=null) AutomationProperties.SetName(btn,tip);
        if(action!=null)btn.Click+=(_,_)=>action();
        return btn;
    }
    public static Button ActionBtn(string title,Action action,bool primary=false,string? icon=null)
    {
        string color=primary?CanvasFill:Ink;
        var content=Row();
        if (icon!=null) content.Children.Add(Icon(icon,16,color).Gap(right:8));
        content.Children.Add(Txt(title,13.5,color,true));
        var btn=Btn(content,action,title,primary?Ink:"Transparent",15);
        if(!primary){btn.BorderThickness=new(1);btn.BorderBrush=Paint("#474747");}
        btn.Height=38;
        btn.Padding=new(15,0,15,0);
        return btn;
    }
    public static Button Link(string title,Action action,string color=Accent)
    {
        var btn=Btn(Txt(title,13.5,color,true),action,title);
        btn.Padding=new(7,6,7,6);
        return btn;
    }
    public static Button Select(string title,string? icon,Action action,double maxWidth=145)
    {
        var content=Row();
        if(icon!=null) content.Children.Add(Icon(icon,16,Muted).Gap(right:8));
        var label=Txt(title,13,Ink);
        label.MaxWidth=maxWidth;
        content.Children.Add(label);
        content.Children.Add(Icon("down",13,Muted).Gap(8));
        var btn=Btn(content,action,title,Sheet,16);
        btn.Height=34;
        btn.Padding=new(12,0,11,0);
        return btn;
    }

    static readonly Dictionary<string,string> shapes = new()
    {
        ["mic"]="M8 5.5 A4,4 0 0 1 16,5.5 L16 11 A4,4 0 0 1 8,11 Z M4.5 10.5 V11 A7.5,7.5 0 0 0 19.5,11 V10.5 M12 19 V22 M9 22 H15",
        ["snippets"]="M13 5 H6 Q3 5 3 8 V18 Q3 21 6 21 H16 Q19 21 19 18 V13 M8 11 H12 M8 15 H14 M18 2 V10 M14 6 H22",
        ["wave"]="M2 10 V14 M7 6 V18 M12 2 V22 M17 7 V17 M22 10 V14",
        ["edit"]="M4 16 L16.5 3.5 Q18 2 19.5 3.5 L21 5 Q22 6 20.5 7.5 L8 20 L3 21 Z M14 6 L18 10",
        ["keyboard"]="M4 5 H20 Q22 5 22 7 V17 Q22 19 20 19 H4 Q2 19 2 17 V7 Q2 5 4 5 Z M6 9 H6.1 M10 9 H10.1 M14 9 H14.1 M18 9 H18.1 M6 12 H6.1 M10 12 H10.1 M14 12 H14.1 M18 12 H18.1 M8 15 H16",
        ["history"]="M3 4 V9 H8 M3.5 8.5 A9.25 9.25 0 1 1 3 15 M12 7 V12 L15.5 14",
        ["book"]="M12 6 Q8 2.5 2 4 V19 Q8 17 12 20 Q16 17 22 19 V4 Q16 2.5 12 6 V20",
        ["usage"]="M4 20 V13 M12 20 V4 M20 20 V9",
        ["key"]="M21.5 8.5 A6.5 6.5 0 1 0 8.8 10.5 L2 17.3 V22 H6 V19 H9 V16 H11 L13 14.5 A6.5 6.5 0 0 0 21.5 8.5 Z M16.5 7 L16.6 7",
        ["settings"]="M10 2 H14 L14.7 4.6 L17 5.9 L19.6 5.2 L21.7 8.7 L19.8 10.7 V13.3 L21.7 15.3 L19.6 18.8 L17 18.1 L14.7 19.4 L14 22 H10 L9.3 19.4 L7 18.1 L4.4 18.8 L2.3 15.3 L4.2 13.3 V10.7 L2.3 8.7 L4.4 5.2 L7 5.9 L9.3 4.6 Z M15.6 12 A3.6 3.6 0 1 1 8.4 12 A3.6 3.6 0 1 1 15.6 12",
        ["globe"]="M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M2 12 H22 M12 2 C6 7 6 17 12 22 C18 17 18 7 12 2",
        ["down"]="M5 9 L12 16 L19 9",
        ["chevrons"]="M7 9 L12 4 L17 9 M7 15 L12 20 L17 15",
        ["right"]="M9 5 L16 12 L9 19",
        ["time"]="M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M12 6 V12 L16 14",
        ["bolt"]="M14 2 L4 14 H11 L10 22 L20 10 H13 Z",
        ["type"]="M3 7 V4 H21 V7 M12 4 V20 M8 20 H16",
        ["copy"]="M10 9 H19 Q21 9 21 11 V20 Q21 22 19 22 H10 Q8 22 8 20 V11 Q8 9 10 9 Z M4 15 Q2 15 2 13 V4 Q2 2 4 2 H13 Q15 2 15 4 V5",
        ["trash"]="M3 6 H21 M9 5 V3 H15 V5 M5 6 L6 20 Q6 22 8 22 H16 Q18 22 18 20 L19 6 M10 10 V17 M14 10 V17",
        ["close"]="M5 5 L19 19 M19 5 L5 19",
        ["plus"]="M12 4 V20 M4 12 H20",
        ["external"]="M14 3 H21 V10 M11 13 L21 3 M9 5 H5 Q3 5 3 7 V19 Q3 21 5 21 H17 Q19 21 19 19 V15",
        ["check"]="M4 12 L10 18 L21 6",
        ["lock"]="M5 10 H19 Q21 10 21 12 V20 Q21 22 19 22 H5 Q3 22 3 20 V12 Q3 10 5 10 Z M7 10 V7 A5 5 0 0 1 17 7 V10 M12 15 V17",
        ["doc"]="M6 2 H14 L20 8 V20 Q20 22 18 22 H6 Q4 22 4 20 V4 Q4 2 6 2 Z M14 2 V8 H20 M8 12 H16 M8 16 H14",
        ["groq"]="M7 15 A6.6 6.6 0 1 1 19 11 V13 C19 18 16 21 11 21 M7 15 Q11 19 15 15",
        ["search"]="M17 10 A7 7 0 1 1 3 10 A7 7 0 1 1 17 10 M15 15 L21 21",
        ["cancel"]="M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M9 9 L15 15 M15 9 L9 15",
        ["stop"]="M6 5 H18 Q19 5 19 6 V18 Q19 19 18 19 H6 Q5 19 5 18 V6 Q5 5 6 5 Z"
    };
    public static Viewbox Icon(string name,double size=20,string color=Ink,double stroke=1.8)
    {
        var shape=new Path{Data=Geometry.Parse(shapes[name]),Stroke=Paint(color),StrokeThickness=stroke,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
        if(name=="stop")shape.Fill=Paint(color);
        var canvas=new Canvas{Width=24,Height=24};
        canvas.Children.Add(shape);
        return new Viewbox {Width=size,Height=size,Child=canvas,VerticalAlignment=VerticalAlignment.Center};
    }
    public static Border Tile(string icon,string fill=Selected,string color=Accent,double size=38)
    {
        var tile=Box(Icon(icon,size*.52,color,2),fill,size*.30);
        tile.Width=tile.Height=size;
        tile.VerticalAlignment=VerticalAlignment.Center;
        return tile;
    }
    public static Border Logo(Engine engine,double size=38)
        =>engine.Groq ? Tile("groq","#422C25","#FF8B61",size) : Tile("wave","#213E37","#65E8C0",size);
    public static StackPanel Keys(string shortcut,bool large=false)
    {
        var row=Row();
        foreach(var key in shortcut.Split(" + "))
        {
            var cap=Box(Txt(key,large?15:12,Ink,true).Center(),"#323232",large?7:5,"#515151");
            cap.BorderThickness=new(1,1,1,2);
            cap.MinWidth=large?39:24;
            cap.Padding=large?new(12,7,12,7):new(7,2,7,2);
            row.Children.Add(cap.Gap(large?6:3));
        }
        return row;
    }
}

using System.Windows;
using System.Windows.Media;
using static Murmur.Ui;

namespace Murmur;

internal sealed class Ribbon : FrameworkElement
{
    // Interpolate the two edges of each strand using cubic Bézier segments.
    static readonly double[][] curves =
    [
        [ .53, .12,.54, .17,.98, .30,.56, .40,.22,.439,-.16,.537,.32, .626,.76,.644,1.06,.78,.59, .90,.17,.93,.51,1,.49 ],
        [ .53, .12,.55, .20,.20, .31,.44, .42,.68,.418,1.18,.555,.63, .65,.25,.69,.09,.80,.41, .88,.64,.93,.47,1,.49 ],
        [ .53, .14,.54, .195,.78, .31,.55, .414,.34,.465,-.09,.55,.37, .64,.85,.68,.86,.78,.53, .88,.20,.94,.53,1,.49 ],
        [ .53, .09,.54, .15,.20, .29,.55, .376,.78,.45,.984,.549,.54, .66,.05,.71,.25,.80,.52, .87,.73,.96,.48,1,.49 ],
        [ .53, .12,.53, .18,.15, .285,.43, .371,.66,.455,.90,.58,.53, .68,.23,.721,-.04,.82,.48, .88,.78,.96,.50,1,.49 ],
        [ .53, .12,.51, .18,.88, .31,.51, .42,.17,.439,.42,.57,.52, .65,.58,.72,.95,.82,.47, .89,.15,.96,.48,1,.49 ]
    ];
    double amplitude=1,phase;
    public void Update(double level,double seconds)
    {
        amplitude=.3+level*.85;
        phase=seconds*3;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        var w=ActualWidth;
        var h=ActualHeight;
        if(w<1||h<1)return;
        for(int family=2;family>=0;family--)
        {
            var a=curves[family*2]; var b=curves[family*2+1];
            var ink=new LinearGradientBrush(new GradientStopCollection
            {
                new(Paint("#31B9FD").Color,0),new(Paint(family==0?"#27B3FA":"#46D6EB").Color,.18),
                new(Paint(family==2?"#78ABFF":"#506BFF").Color,.335),
                new(Paint(family==1?"#B690FF":"#7940FC").Color,.49),
                new(Paint(family==0?"#AD4BF8":"#8039FF").Color,.63),
                new(Paint(family==2?"#FA6AB6":"#EF69CD").Color,.77),new(Paint("#FF9C8B").Color,1)
            },0);
            var pen=new Pen(ink,family==0?1.32:.98);
            pen.Freeze();
            int count=family==0?74:44;
            for(int line=0;line<count;line++)
            {
                double t=line/(count-1.0);
                double s=.5-.5*Math.Cos(t*Math.PI);
                double V(int k)=>a[k]+s*(b[k]-a[k]);
                Point P(int k)
                {
                    double x=V(k);
                    x+=Math.Sin(s*Math.PI)*.10*Math.Sin(x*Math.PI)*Math.Cos(family*2.45);
                    double motion=phase==0?0:.09*Math.Sin(phase+x*11+family)*Math.Sin(x*Math.PI);
                    return new Point(x*w,(.5+(V(k+1)-.5+motion)*amplitude)*h);
                }
                var path=new StreamGeometry();
                using(var ctx=path.Open())
                {
                    ctx.BeginFigure(new Point(0,.53*h),false,false);
                    for(int k=1;k<a.Length;k+=6)ctx.BezierTo(P(k),P(k+2),P(k+4),true,true);
                }
                path.Freeze();
                dc.PushOpacity(family switch {0=>.40+.42*Math.Abs(t-.5),1=>.30,_=>.21});
                dc.DrawGeometry(null,pen,path);
                dc.Pop();
            }
        }
    }
}

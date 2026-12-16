using System;
using System.Collections.Generic;
using System.Linq;
namespace ARV.Productivity
{
    internal struct FinishPoint
    {
        internal double X,Y;
        internal FinishPoint(double x,double y){X=x;Y=y;}
    }
    internal struct FinishEdge
    {
        internal FinishPoint A,B;
        internal FinishEdge(FinishPoint a,FinishPoint b){A=a;B=b;}
    }
    internal static class FinishGeometryMath
    {
        // Cover each source segment by the union of tolerance capsules around target segments.
        // This checks the entire segment, not just its ends or a few sample points.
        internal static bool Covered(IList<FinishEdge> source,IList<FinishEdge> target,double tolerance)
        {
            if(source.Count==0||target.Count==0)return false;
            return source.All(s=>Covered(s,target,tolerance));
        }
        private static bool Covered(FinishEdge source,IList<FinishEdge> target,double tolerance)
        {
            var intervals=new List<double[]>();
            foreach(var edge in target)
            {
                Circle(source,edge.A,tolerance,intervals);Circle(source,edge.B,tolerance,intervals);
                double dx=edge.B.X-edge.A.X,dy=edge.B.Y-edge.A.Y,length=Math.Sqrt(dx*dx+dy*dy);
                if(length<1e-12)continue;
                dx/=length;dy/=length;
                double px=source.A.X-edge.A.X,py=source.A.Y-edge.A.Y;
                double sx=source.B.X-source.A.X,sy=source.B.Y-source.A.Y,lo=0,hi=1;
                if(Clip(px*dx+py*dy,sx*dx+sy*dy,0,length,ref lo,ref hi)&&
                   Clip(-px*dy+py*dx,-sx*dy+sy*dx,-tolerance,tolerance,ref lo,ref hi))intervals.Add(new[]{lo,hi});
            }
            double end=0;
            foreach(var interval in intervals.OrderBy(i=>i[0]))
            {if(interval[0]>end+1e-9)return false;end=Math.Max(end,interval[1]);if(end>=1-1e-9)return true;}
            return false;
        }
        private static bool Clip(double a,double b,double min,double max,ref double lo,ref double hi)
        {
            if(Math.Abs(b)<1e-14)return a>=min&&a<=max;
            double x=(min-a)/b,y=(max-a)/b;
            lo=Math.Max(lo,Math.Min(x,y));hi=Math.Min(hi,Math.Max(x,y));return lo<=hi;
        }
        private static void Circle(FinishEdge source,FinishPoint center,double radius,List<double[]> output)
        {
            double dx=source.B.X-source.A.X,dy=source.B.Y-source.A.Y;
            double px=source.A.X-center.X,py=source.A.Y-center.Y;
            double a=dx*dx+dy*dy,b=2*(px*dx+py*dy),c=px*px+py*py-radius*radius;
            if(a<1e-24){if(c<=0)output.Add(new[]{0d,1d});return;}
            double d=b*b-4*a*c;if(d<0)return;
            double lo=Math.Max(0,(-b-Math.Sqrt(d))/(2*a)),hi=Math.Min(1,(-b+Math.Sqrt(d))/(2*a));
            if(lo<=hi)output.Add(new[]{lo,hi});
        }
        internal static double Distance(FinishPoint p,FinishEdge edge)
        {
            double dx=edge.B.X-edge.A.X,dy=edge.B.Y-edge.A.Y,length=dx*dx+dy*dy;
            double t=length<1e-24?0:Math.Max(0,Math.Min(1,((p.X-edge.A.X)*dx+(p.Y-edge.A.Y)*dy)/length));
            double x=p.X-edge.A.X-t*dx,y=p.Y-edge.A.Y-t*dy;return Math.Sqrt(x*x+y*y);
        }
    }
}

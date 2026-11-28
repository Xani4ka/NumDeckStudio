using System;
using System.Collections.Generic;
using System.Windows;

namespace NumDeck {
 // Edges reference step indexes; negative indexes name the visual Then headers.
 internal sealed class BranchMap {
  internal readonly Dictionary<int,Point> Positions=new Dictionary<int,Point>();
  internal readonly List<Tuple<int,int>> Edges=new List<Tuple<int,int>>();
  internal const int Start=int.MinValue, Finish=int.MaxValue;
  readonly Dictionary<int,int> ends=new Dictionary<int,int>(), alternatives=new Dictionary<int,int>(), widths=new Dictionary<int,int>();
  readonly HashSet<int> detached=new HashSet<int>();
  internal int First;
  internal static BranchMap Build(IList<Step> steps){
   var m=new BranchMap();var stack=new Stack<int>();
   for(int i=0;i<steps.Count;i++){
    if(steps[i].Detached){m.detached.Add(i);continue;}
    string id=steps[i].Id;if(BlockLogic.IsCondition(id))stack.Push(i);
    else if(id==BlockLogic.Else){if(stack.Count==0||m.alternatives.ContainsKey(stack.Peek()))return null;m.alternatives.Add(stack.Peek(),i);}
    else if(id==BlockLogic.End){if(stack.Count==0)return null;m.ends.Add(stack.Pop(),i);}
   }
   if(stack.Count!=0||m.ends.Count==0)return null;
   int width=m.Width(0,steps.Count);int prev=Start,row=0;m.Layout(0,steps.Count,0,width,ref row,ref prev);m.Connect(prev,Finish);int n=0;foreach(int i in m.detached)m.Put(i,width,n++);return m;
  }
  int Width(int lo,int hi){int w=1;for(int i=lo;i<hi;i++){int end,alt;if(!ends.TryGetValue(i,out end))continue;if(!alternatives.TryGetValue(i,out alt))alt=end;
   int size=Width(i+1,alt)+Width(alt+1,end);widths.Add(i,size);w=Math.Max(w,size);i=end;}return w;}
  int LaneWidth(int lo,int hi){int w=1;for(int i=lo;i<hi;i++){int size;if(widths.TryGetValue(i,out size)){w=Math.Max(w,size);i=ends[i];}}return w;}
  void Put(int id,double lane,int row){Positions[id]=new Point(32+lane*240,112+row*100);}
  void Connect(int a,int b){Edges.Add(Tuple.Create(a,b));if(a==Start)First=b;}
  void Layout(int lo,int hi,double left,int width,ref int row,ref int prev){
   double center=left+(width-1)*.5;
   for(int i=lo;i<hi;i++){if(detached.Contains(i))continue;Put(i,center,row++);Connect(prev,i);prev=i;int end,alt;if(!ends.TryGetValue(i,out end))continue;
    bool hasElse=alternatives.TryGetValue(i,out alt);if(!hasElse)alt=end;
    int lw=LaneWidth(i+1,alt),rw=LaneWidth(alt+1,end);double x=left+(width-lw-rw)*.5;
    int a=~i,b=hasElse?alt:i,ar=row+1,br=row+1;Put(a,x+(lw-1)*.5,row);Connect(i,a);
    Layout(i+1,alt,x,lw,ref ar,ref a);
    if(hasElse){Put(b,x+lw+(rw-1)*.5,row);Connect(i,b);Layout(alt+1,end,x+lw,rw,ref br,ref b);}
    row=Math.Max(ar,br);Put(end,center,row++);Connect(a,end);Connect(b,end);prev=end;i=end;
   }
  }
 }
}

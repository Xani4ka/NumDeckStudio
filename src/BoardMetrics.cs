using System;

namespace NumDeck {
 internal struct BoardMetrics {
  internal const double Gap=12;
  internal readonly double PitchWidth,PitchHeight;
  private BoardMetrics(double width,double height) {PitchWidth=width;PitchHeight=height;}
  internal double UsedWidth {get {return 4*PitchWidth;}}
  internal double UsedHeight(int rows) {return rows*PitchHeight;}
  internal static BoardMetrics Fit(double width,double height,int rows) {
   // Layout, not a scale transform: text and strokes keep their own DIP sizes.
   double row=Math.Min(80,4*Math.Floor(Math.Min(height/rows,width/(4*1.15))/4));
   row=Math.Max(24,row);
   double col=Math.Min(92,Math.Max(row,4*Math.Floor(row*1.15/4)));
   return new BoardMetrics(col,row);
  }
 }
}

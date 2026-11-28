using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
namespace NumDeck {
 // Isolated diagnostic: no UI, settings, process enumeration, actions or real waits.
 internal static class ScenarioBench {
  static readonly Func<DateTime> clock=()=>new DateTime(2026,1,1,12,0,0);
  static readonly Func<string,bool> process=n=>false;
  static List<Step> Sample(){var s=new List<Step>{new Step(BlockLogic.At,"09:00"),new Step("delay","100"),new Step(BlockLogic.Else,""),new Step(BlockLogic.Before,"18:00"),new Step("delay","200"),new Step(BlockLogic.Else,""),new Step("delay","300"),new Step(BlockLogic.End,""),new Step(BlockLogic.End,"")};while(s.Count<24)s.Add(new Step("delay","0"));return s;}
  static int Run(List<Step> sample){var steps=sample.Select(s=>s.Copy()).ToList();BlockLogic.Plan p;if(BlockLogic.Compile(steps,out p)!=null)throw new InvalidOperationException();return BlockLogic.Selected(steps,p,process,clock).Count();}
  internal static string Measure(){var sample=Sample();for(int i=0;i<200;i++)Run(sample);var batch=new double[101];for(int j=0;j<batch.Length;j++){var t=Stopwatch.StartNew();for(int i=0;i<100;i++)Run(sample);batch[j]=t.Elapsed.TotalMilliseconds*10;}Array.Sort(batch);
   var scenarios=new SavedScenario[1000];long baseline=GC.GetTotalMemory(true);for(int i=0;i<scenarios.Length;i++){var s=scenarios[i]=new SavedScenario("bench-"+i);s.Content.Steps=Sample();}long bytes=GC.GetTotalMemory(true)-baseline;GC.KeepAlive(scenarios);
   return String.Format(CultureInfo.InvariantCulture,"24 steps, three paths; snapshot + compile + traversal, batch mean median {0:F2} us, p95 {1:F2} us. Managed heap delta for 1000 synthetic saved scenarios: {2} bytes (shared literals, no artwork/UI/history).",batch[50],batch[95],bytes);}
 }
}

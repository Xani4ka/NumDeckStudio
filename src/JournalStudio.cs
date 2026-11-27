using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace NumDeck {
 internal sealed partial class Studio {
  const int JournalLimit=150;
  readonly ObservableCollection<string> trace=new ObservableCollection<string>();
  bool journalEnabled,journalScrollPending;
  void InitializeJournal(){
   Get<ItemsControl>("JournalEntries").ItemsSource=trace;
   Get<Button>("JournalToggle").Click+=(s,e)=>SetJournalEnabled(!journalEnabled);
   Get<Button>("JournalOff").Click+=(s,e)=>{SetJournalEnabled(false);Get<Button>("JournalToggle").Focus();};
   SetJournalEnabled(false);
  }
  void SetJournalEnabled(bool enabled){
   journalEnabled=enabled;if(!enabled)trace.Clear();
   Get<Border>("JournalDrawer").Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
   Get<TextBlock>("JournalEmpty").Visibility=trace.Count==0?Visibility.Visible:Visibility.Collapsed;
   if(center!=null)LayoutDocks();
   var button=Get<Button>("JournalToggle");button.Background=B(enabled?"#364354":"#303030");button.BorderBrush=B(enabled?"#6482A0":Line);
   string label=Loc.T(enabled?"Выключить журнал":"Включить журнал");button.ToolTip=label;AutomationProperties.SetName(button,label);
  }
  void LogLine(string text){
   if(!journalEnabled)return;
   if(trace.Count>=JournalLimit)trace.RemoveAt(0);trace.Add(text);Get<TextBlock>("JournalEmpty").Visibility=Visibility.Collapsed;
   if(journalScrollPending)return;journalScrollPending=true;
   window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{journalScrollPending=false;if(journalEnabled)Get<ScrollViewer>("JournalScroll").ScrollToEnd();}));
  }
 }
}

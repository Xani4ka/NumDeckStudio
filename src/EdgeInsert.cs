using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace NumDeck {
 internal sealed partial class Studio {
  Button edgePlus;Tuple<int,bool> edgeInsert;static readonly Pen EdgeHit=new Pen(Brushes.Black,18);
  Tuple<int,bool> Insertion(int from,int to){if(from==BranchMap.Start)return Tuple.Create(0,false);if(from<0)return Tuple.Create((~from)+1,false);if(to>=0&&to<Current.Steps.Count&&BlockLogic.IsCondition(Current.Steps[from].Id)){if(Current.Steps[to].Id==BlockLogic.Else)return Tuple.Create(to+1,false);if(Current.Steps[to].Id==BlockLogic.End)return Tuple.Create(to,true);}return Tuple.Create(from+1,false);}
  void InitEdgeInsert(){edgePlus=CanvasTool("+",Loc.T("Вставить на связи"),()=>{if(running||edgeInsert==null)return;var at=edgeInsert;ShowChoices(edgePlus,Catalog.Actions.Where(a=>a.Real&&a.Id!=BlockLogic.Else&&a.Id!=BlockLogic.End).Select(a=>new Choice(a.Group+": "+a.Name,a.Icon,false,()=>AddStep(a,null,at.Item1,at.Item2))),280);});edgePlus.Margin=new Thickness(0);edgePlus.Height=edgePlus.Width=edgePlus.MinWidth=24;edgePlus.Padding=new Thickness(0);System.Windows.Controls.Panel.SetZIndex(edgePlus,8);
   graph.MouseMove+=(s,e)=>{if(edgePlus.IsMouseOver||choicesPopup!=null&&choicesPopup.IsOpen)return;edgePlus.Visibility=Visibility.Collapsed;edgeInsert=null;if(running||e.LeftButton!=MouseButtonState.Released||endBlock==null||CardAt(e.GetPosition(graph))>=0)return;var p=e.GetPosition(graph);foreach(System.Windows.Shapes.Path path in lines.Children){if(!path.Data.StrokeContains(EdgeHit,p))continue;edgeInsert=path.Tag as Tuple<int,bool>;if(edgeInsert!=null){Place(edgePlus,p.X-12,p.Y-12);edgePlus.Visibility=Visibility.Visible;}break;}};graph.MouseLeave+=(s,e)=>{if(choicesPopup==null||!choicesPopup.IsOpen)edgePlus.Visibility=Visibility.Collapsed;};}
 }
}

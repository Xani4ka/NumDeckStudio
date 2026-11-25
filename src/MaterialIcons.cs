using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Xml;

namespace NumDeck {
 internal static class MaterialIcons {
  const string Prefix="NumDeck.Material.";
  public static Geometry Load(string name) {
   using(var stream=typeof(MaterialIcons).Assembly.GetManifestResourceStream(Prefix+name+".svg")) {
    if(stream==null) throw new InvalidDataException("Missing Material icon: "+name);
    var document=new XmlDocument {XmlResolver=null};document.Load(stream);
    var group=new GeometryGroup {FillRule=FillRule.Nonzero};
    AddShapes(document.DocumentElement,group);
    if(group.Children.Count==0) throw new InvalidDataException("Empty Material icon: "+name);
    group.Freeze();return group;
   }
  }
  static void AddShapes(XmlElement node, GeometryGroup group) {
   if(node.GetAttribute("fill")=="none")return;
   switch(node.LocalName) {
    case "svg": case "g": foreach(var child in node.ChildNodes.OfType<XmlElement>())AddShapes(child,group); break;
    case "path": group.Children.Add(Geometry.Parse((node.GetAttribute("fill-rule")=="evenodd"?"F0 ":"F1 ")+node.GetAttribute("d")));break;
    case "circle":
     double x=Number(node,"cx"),y=Number(node,"cy"),r=Number(node,"r");group.Children.Add(new EllipseGeometry(new Point(x,y),r,r));break;
    default: throw new InvalidDataException("Unsupported shape in embedded SVG: "+node.LocalName);
   }
  }
  static double Number(XmlElement node,string name) {return Double.Parse(node.GetAttribute(name),CultureInfo.InvariantCulture);}
  public static void VerifyAll() {
   foreach(var name in typeof(MaterialIcons).Assembly.GetManifestResourceNames().Where(n=>n.StartsWith(Prefix)&&n.EndsWith(".svg"))) {
    var icon=Load(name.Substring(Prefix.Length,name.Length-Prefix.Length-4));
    var box=icon.Bounds;
    Studio.Check(!box.IsEmpty && box.Width>0 && box.Height>0 && box.Left>=-.1 && box.Top>=-.1 && box.Right<=24.1 && box.Bottom<=24.1,"SVG viewBox: "+name);
   }
  }
 }
}

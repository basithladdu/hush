using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Xml.Linq;

namespace Hush
{
    /// A character is one .svg file. Add a file with the same group ids and a name in Request.Characters, and it moves.
    /// Only <g id> and <path> with d, fill, stroke, stroke-width, stroke-linecap and stroke-dasharray are read.
    sealed class Character
    {
        public const double Middle = 140, Edge = 190;

        public readonly Canvas Back, Front;
        readonly Dictionary<string, Canvas> groups = new Dictionary<string, Canvas>();
        readonly Line armL, armR;
        readonly double cover;

        public Character(string name)
        {
            XElement svg;
            using (var file = typeof(Character).Assembly.GetManifestResourceStream(name + ".svg")) svg = XElement.Load(file);
            cover = Number(svg, "data-cover", 0);
            foreach (var child in svg.Elements()) Read(child, null);
            Back = groups["back"];
            Front = groups["front"];
            var sleeve = Paint(svg, "data-sleeve");
            armL = Arm(sleeve);
            armR = Arm(sleeve);
        }

        Line Arm(Brush sleeve)
        {
            var arm = new Line { Stroke = sleeve, StrokeThickness = 24, StrokeEndLineCap = PenLineCap.Round };
            Front.Children.Insert(0, arm);
            return arm;
        }

        static string Text(XElement e, string name) { var a = e.Attribute(name); return a == null ? null : a.Value; }
        static double Number(XElement e, string name, double otherwise) { var t = Text(e, name); return t == null ? otherwise : double.Parse(t, CultureInfo.InvariantCulture); }
        static Brush Paint(XElement e, string name) { var t = Text(e, name); return t == null ? null : (Brush)new BrushConverter().ConvertFromInvariantString(t); }

        void Read(XElement element, Canvas parent)
        {
            if (element.Name.LocalName == "g")
            {
                var group = new Canvas();
                groups[Text(element, "id")] = group;
                if (parent != null) parent.Children.Add(group);
                foreach (var child in element.Elements()) Read(child, group);
                return;
            }
            double width = Number(element, "stroke-width", 1);
            var path = new Path { Data = Geometry.Parse(Text(element, "d")), Fill = Paint(element, "fill"), Stroke = Paint(element, "stroke"), StrokeThickness = width };
            if (Text(element, "stroke-linecap") == "round") path.StrokeStartLineCap = path.StrokeEndLineCap = PenLineCap.Round;
            var dashes = Text(element, "stroke-dasharray");
            // WPF counts dashes in line widths, SVG in pixels.
            if (dashes != null) path.StrokeDashArray = new DoubleCollection(dashes.Split(' ').Select(d => double.Parse(d, CultureInfo.InvariantCulture) / width));
            if (dashes != null) path.StrokeDashCap = PenLineCap.Flat;
            parent.Children.Add(path);
        }

        /// covered: paws over the eyes, 0 to 1. shut: eyelids, 0 to 1. lookX and lookY: -1 to 1. sad: ears down, 0 to 1.
        public void Pose(double covered, double shut, double lookX, double lookY, double sad, double wag, double bagSize)
        {
            double lift = cover * covered;
            groups["pawL"].RenderTransform = new TranslateTransform(18 * covered, lift);
            groups["pawR"].RenderTransform = new TranslateTransform(-18 * covered, lift);
            Reach(armL, 94, 85 + 18 * covered, lift);
            Reach(armR, 186, 195 - 18 * covered, lift);
            groups["pupils"].RenderTransform = new TranslateTransform(lookX * 4, lookY * 4);
            groups["eyes"].RenderTransform = new ScaleTransform(1, 1 - 0.92 * shut, Middle, Edge - 2 + cover);
            groups["head"].RenderTransform = new RotateTransform(lookX * 2.5, Middle, 170);
            groups["earL"].RenderTransform = new RotateTransform(-22 * sad, 98, 60);
            groups["earR"].RenderTransform = new RotateTransform(22 * sad, 182, 60);
            groups["tail"].RenderTransform = new RotateTransform(wag, 190, 310);
            groups["bag"].RenderTransform = new ScaleTransform(bagSize, bagSize, 48, 210);
        }

        static void Reach(Line arm, double shoulder, double paw, double lift)
        {
            arm.Visibility = lift < -4 ? Visibility.Visible : Visibility.Hidden;
            arm.X1 = shoulder; arm.Y1 = Edge;
            arm.X2 = paw; arm.Y2 = Edge + lift;
        }
    }
}

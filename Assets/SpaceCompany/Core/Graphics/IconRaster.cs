using System;

namespace SpaceCompany.Core.Graphics
{
    using Math = System.Math;

    /// <summary>Small interface icons, drawn for the game.</summary>
    public enum UiIcon
    {
        Pause,
        Play,
        Slower,
        Faster,
        Finances,
        Research,
        Market,
        Sites,
        Satellites,
        Hangar,
        Launch,
        Facilities,
        Save,
        Companies,
        Music,
        Network,
        Programmes,
        Crew,
        Staff,
        /// <summary>A wrench: servicer spacecraft and their jobs.</summary>
        Servicing,
        /// <summary>A satellite dish: the company's ground stations.</summary>
        Dish,
    }

    /// <summary>
    /// Draws the interface icons from signed distance functions, so they stay smooth at any size.
    /// Icons are white with soft edges in the alpha channel; the interface tints them.
    /// Shapes are laid out in a square from -1 to 1 with y pointing up.
    /// </summary>
    public static class IconRaster
    {
        private readonly struct V2
        {
            public readonly double X, Y;
            public V2(double x, double y) { X = x; Y = y; }
            public static V2 operator -(V2 a, V2 b) => new V2(a.X - b.X, a.Y - b.Y);
            public static V2 operator +(V2 a, V2 b) => new V2(a.X + b.X, a.Y + b.Y);
            public static V2 operator *(V2 a, double s) => new V2(a.X * s, a.Y * s);
            public double Length => Math.Sqrt(X * X + Y * Y);
            public static double Dot(V2 a, V2 b) => a.X * b.X + a.Y * b.Y;
        }

        public static readonly UiIcon[] All = (UiIcon[])Enum.GetValues(typeof(UiIcon));

        /// <summary>RGBA bytes, bottom row first (the order textures expect).</summary>
        public static byte[] RenderRgba(UiIcon icon, int size)
        {
            if (size < 4) throw new ArgumentOutOfRangeException(nameof(size));
            var data = new byte[size * size * 4];
            double pixel = 2.0 / size;
            for (int row = 0; row < size; row++)
            {
                double y = -1 + (row + 0.5) * pixel;
                for (int col = 0; col < size; col++)
                {
                    double x = -1 + (col + 0.5) * pixel;
                    double coverage = Math.Max(0, Math.Min(1, 0.5 - Distance(icon, x, y) / pixel));
                    int i = (row * size + col) * 4;
                    data[i] = 255;
                    data[i + 1] = 255;
                    data[i + 2] = 255;
                    data[i + 3] = (byte)Math.Round(coverage * 255);
                }
            }
            return data;
        }

        /// <summary>Signed distance to the icon's shape: negative inside.</summary>
        public static double Distance(UiIcon icon, double x, double y)
        {
            var p = new V2(x, y);
            switch (icon)
            {
                case UiIcon.Pause:
                    return Math.Min(Box(p, new V2(-0.32, 0), 0.15, 0.62, 0.07), Box(p, new V2(0.32, 0), 0.15, 0.62, 0.07));
                case UiIcon.Play:
                    return Polygon(p, new V2(-0.42, -0.66), new V2(0.68, 0), new V2(-0.42, 0.66)) - 0.06;
                case UiIcon.Faster:
                    return Math.Min(Polygon(p, new V2(-0.86, -0.56), new V2(-0.02, 0), new V2(-0.86, 0.56)),
                        Polygon(p, new V2(0.02, -0.56), new V2(0.86, 0), new V2(0.02, 0.56))) - 0.05;
                case UiIcon.Slower:
                    return Distance(UiIcon.Faster, -x, y);
                case UiIcon.Finances:
                    return Finances(p);
                case UiIcon.Research:
                    return Flask(p);
                case UiIcon.Market:
                    return Briefcase(p);
                case UiIcon.Sites:
                    return Pin(p);
                case UiIcon.Satellites:
                    return Satellite(Rotate(p, -Math.PI / 4) * (1 / 1.12)) * 1.12;
                case UiIcon.Hangar:
                    return Hangar(p);
                case UiIcon.Launch:
                    return Rocket(Rotate(p, Math.PI / 4));
                case UiIcon.Facilities:
                    return Factory(p);
                case UiIcon.Save:
                    return Floppy(p);
                case UiIcon.Companies:
                    return Stocks(p);
                case UiIcon.Music:
                    return Notes(p);
                case UiIcon.Network:
                    return Antenna(p);
                case UiIcon.Programmes:
                    return Station(p);
                case UiIcon.Crew:
                    return Helmet(p);
                case UiIcon.Staff:
                    return People(p);
                case UiIcon.Servicing:
                    return Wrench(Rotate(p, -Math.PI / 4));
                case UiIcon.Dish:
                    return Dish(p);
                default:
                    return 1;
            }
        }

        // ----- Icons --------------------------------------------------------------------------------

        private static double Stocks(V2 p)
        {
            // A share price climbing to an arrowhead, over a baseline.
            var a = new V2(-0.84, -0.4);
            var b = new V2(-0.36, 0.04);
            var c = new V2(-0.02, -0.26);
            var d = new V2(0.5, 0.3);
            double line = Math.Min(Segment(p, a, b), Math.Min(Segment(p, b, c), Segment(p, c, d))) - 0.09;
            double head = Polygon(p, new V2(0.82, 0.64), new V2(0.36, 0.5), new V2(0.7, 0.16)) - 0.03;
            double axis = Box(p, new V2(0, -0.8), 0.9, 0.065, 0.04);
            return Math.Min(Math.Min(line, head), axis);
        }

        private static double Station(V2 p)
        {
            // A space station: a long truss with a pressurised module in the middle and two pairs of solar wings.
            double truss = Box(p, new V2(0, 0), 0.9, 0.05, 0.02);
            double module = Box(p, new V2(0, 0), 0.17, 0.3, 0.1);
            double node = Box(p, new V2(0, -0.42), 0.09, 0.14, 0.04);
            double wings = 1;
            foreach (double x in new[] { -0.6, 0.6 })
            {
                wings = Math.Min(wings, Box(p, new V2(x, 0.43), 0.2, 0.3, 0.03));
                wings = Math.Min(wings, Box(p, new V2(x, -0.43), 0.2, 0.3, 0.03));
            }
            return Math.Min(Math.Min(truss, Math.Min(module, node)), wings);
        }

        private static double Helmet(V2 p)
        {
            // An astronaut's helmet with its visor cut out, on a collar ring.
            var centre = new V2(0, 0.14);
            double shell = Circle(p - centre, 0.7);
            double visor = Box(p, new V2(0, 0.2), 0.44, 0.26, 0.22);
            double helmet = Math.Max(shell, -(visor + 0.0));
            double glint = Box(p, new V2(-0.16, 0.28), 0.08, 0.05, 0.04);
            double collar = Box(p, new V2(0, -0.72), 0.56, 0.13, 0.08);
            return Math.Min(Math.Min(helmet, glint), collar);
        }

        private static double People(V2 p)
        {
            // Two people, one in front of the other: a head and rounded shoulders each.
            double Person(V2 at, double scale)
            {
                double head = Circle(p - (at + new V2(0, 0.42 * scale)), 0.25 * scale);
                double body = Box(p, at + new V2(0, -0.28 * scale), 0.46 * scale, 0.3 * scale, 0.28 * scale);
                return Math.Min(head, body);
            }
            double front = Person(new V2(0.2, -0.12), 1);
            double back = Person(new V2(-0.34, 0.06), 0.82);
            // A thin gap where the front person overlaps the one behind.
            back = Math.Max(back, -(front - 0.09));
            return Math.Min(front, back);
        }

        private static double Wrench(V2 p)
        {
            // An open-ended spanner, standing upright before it is turned: a round head with a jaw cut into it, and a handle.
            double handle = Box(p, new V2(0, -0.3), 0.13, 0.55, 0.12);
            double head = Circle(p - new V2(0, 0.42), 0.36);
            double jaw = Box(p, new V2(0, 0.66), 0.14, 0.26, 0.02);
            return Math.Min(handle, Math.Max(head, -jaw));
        }

        private static double Dish(V2 p)
        {
            // A ground-station dish on its stand, pointing up and to the right, with the feed at its focus.
            var centre = new V2(-0.12, 0.2);
            var q = Rotate(p - centre, Math.PI / 4);
            double bowl = Math.Max(Circle(q, 0.58), q.Y);
            var axis = new V2(Math.Cos(Math.PI / 4), Math.Sin(Math.PI / 4));
            var focus = centre + axis * 0.52;
            double feed = Math.Min(Segment(p, centre, focus) - 0.045, Circle(p - focus, 0.09));
            double stand = Segment(p, centre, new V2(-0.12, -0.62)) - 0.08;
            double foot = Box(p, new V2(-0.12, -0.76), 0.46, 0.08, 0.05);
            return Math.Min(Math.Min(bowl, feed), Math.Min(stand, foot));
        }

        private static double Antenna(V2 p)
        {
            // A mast with a beacon on top, sending radio waves out to both sides.
            var top = new V2(0, 0.2);
            double beacon = Circle(p - top, 0.14);
            double mast = Polygon(p, new V2(-0.26, -0.86), new V2(0.26, -0.86), new V2(0.045, 0.1), new V2(-0.045, 0.1)) - 0.01;
            double waves = 1;
            foreach (double r in new[] { 0.38, 0.64 })
            {
                waves = Math.Min(waves, Arc(p, top, r, 0.62, 0.06, 0));
                waves = Math.Min(waves, Arc(p, top, r, 0.62, 0.06, Math.PI));
            }
            return Math.Min(Math.Min(beacon, mast), waves);
        }

        /// <summary>A thick arc of a circle round <paramref name="centre"/>, spanning ±<paramref name="halfAngle"/> about <paramref name="direction"/>.</summary>
        private static double Arc(V2 p, V2 centre, double radius, double halfAngle, double thickness, double direction)
        {
            var q = Rotate(p - centre, -direction);
            double angle = Math.Atan2(q.Y, q.X);
            if (Math.Abs(angle) <= halfAngle) return Math.Abs(q.Length - radius) - thickness;
            var end1 = new V2(radius * Math.Cos(halfAngle), radius * Math.Sin(halfAngle));
            var end2 = new V2(radius * Math.Cos(halfAngle), -radius * Math.Sin(halfAngle));
            return Math.Min((q - end1).Length, (q - end2).Length) - thickness;
        }

        private static double Notes(V2 p)
        {
            // Two quavers joined by a slanted beam.
            double left = NoteHead(p, new V2(-0.46, -0.52));
            double right = NoteHead(p, new V2(0.5, -0.36));
            double stems = Math.Min(Box(p, new V2(-0.24, 0.06), 0.06, 0.56, 0), Box(p, new V2(0.72, 0.22), 0.06, 0.56, 0));
            double beam = Polygon(p, new V2(-0.3, 0.46), new V2(0.78, 0.66), new V2(0.78, 0.86), new V2(-0.3, 0.66));
            return Math.Min(Math.Min(left, right), Math.Min(stems, beam));
        }

        private static double NoteHead(V2 p, V2 centre)
        {
            var q = Rotate(p - centre, 0.45);
            double rx = 0.27, ry = 0.19;
            double k = Math.Sqrt(q.X * q.X / (rx * rx) + q.Y * q.Y / (ry * ry));
            return (k - 1) * ry;
        }

        private static double Finances(V2 p)
        {
            double bars = Math.Min(Box(p, new V2(-0.56, -0.38), 0.17, 0.3, 0.06),
                Math.Min(Box(p, new V2(0, -0.2), 0.17, 0.48, 0.06), Box(p, new V2(0.56, 0.02), 0.17, 0.7, 0.06)));
            return bars;
        }

        private static double Flask(V2 p)
        {
            double neck = Box(p, new V2(0, 0.5), 0.2, 0.36, 0);
            double cone = Polygon(p, new V2(-0.2, 0.3), new V2(-0.74, -0.7), new V2(0.74, -0.7), new V2(0.2, 0.3)) - 0.08;
            double glass = Math.Min(neck, cone);
            double outline = Math.Abs(glass) - 0.065;
            double liquid = Math.Max(glass + 0.17, p.Y + 0.22);
            double rim = Box(p, new V2(0, 0.84), 0.33, 0.075, 0.04);
            return Math.Min(Math.Min(outline, liquid), rim);
        }

        private static double Briefcase(V2 p)
        {
            double body = Box(p, new V2(0, -0.2), 0.88, 0.56, 0.14);
            double seam = Box(p, new V2(0, -0.08), 1, 0.045, 0);
            double clasp = Box(p, new V2(0, -0.08), 0.15, 0.12, 0.04);
            double handle = Math.Abs(Box(p, new V2(0, 0.42), 0.3, 0.26, 0.12)) - 0.075;
            handle = Math.Max(handle, 0.36 - p.Y);
            double cut = Math.Min(seam, clasp - 0.06);
            return Math.Min(Math.Min(Math.Max(body, -cut), clasp), handle);
        }

        private static double Pin(V2 p)
        {
            // A circle with lines tangent to it meeting at the point: a teardrop.
            var center = new V2(0, 0.26);
            const double r = 0.56;
            var apex = new V2(0, -0.88);
            double d = (center - apex).Length;
            double half = Math.Asin(r / d);
            double a1 = -Math.PI / 2 + (Math.PI / 2 - half);
            double a2 = -Math.PI / 2 - (Math.PI / 2 - half);
            var t1 = center + new V2(Math.Cos(a1), Math.Sin(a1)) * r;
            var t2 = center + new V2(Math.Cos(a2), Math.Sin(a2)) * r;
            double drop = Math.Min(Circle(p - center, r), Polygon(p, apex, t1, t2));
            return Math.Max(drop, -Circle(p - center, 0.22));
        }

        private static double Satellite(V2 p)
        {
            double body = Box(p, new V2(0, 0), 0.2, 0.26, 0.05);
            double panels = Math.Min(Box(p, new V2(-0.62, 0), 0.3, 0.2, 0.03), Box(p, new V2(0.62, 0), 0.3, 0.2, 0.03));
            double cells = Math.Min(Box(p, new V2(-0.62, 0), 0.022, 1, 0), Box(p, new V2(0.62, 0), 0.022, 1, 0));
            panels = Math.Max(panels, -cells);
            double struts = Box(p, new V2(0, 0), 0.34, 0.035, 0);
            double mast = Segment(p, new V2(0, 0.26), new V2(0, 0.46)) - 0.035;
            double dish = Circle(p - new V2(0, 0.54), 0.1);
            return Math.Min(Math.Min(body, panels), Math.Min(struts, Math.Min(mast, dish)));
        }

        private static double Hangar(V2 p)
        {
            double walls = Box(p, new V2(0, -0.4), 0.9, 0.42, 0.04);
            double roof = Math.Max(Ellipse(p - new V2(0, -0.05), 0.9, 0.78), -p.Y - 0.05);
            double building = Math.Min(walls, roof);
            double door = Box(p, new V2(0, -0.48), 0.44, 0.48, 0);
            double slats = Math.Min(Box(p, new V2(0, -0.62), 0.44, 0.045, 0), Box(p, new V2(0, -0.36), 0.44, 0.045, 0));
            slats = Math.Max(slats, -0.86 - p.Y);
            return Math.Min(Math.Max(building, -door), Math.Max(slats, building));
        }

        private static double Rocket(V2 p)
        {
            double body = Ellipse(p - new V2(0, 0.06), 0.27, 0.82);
            body = Math.Max(body, -0.52 - p.Y);
            double fins = Math.Min(Polygon(p, new V2(-0.18, -0.08), new V2(-0.2, -0.52), new V2(-0.52, -0.72), new V2(-0.5, -0.4)),
                Polygon(p, new V2(0.18, -0.08), new V2(0.5, -0.4), new V2(0.52, -0.72), new V2(0.2, -0.52))) - 0.03;
            double window = Circle(p - new V2(0, 0.24), 0.1);
            double flame = Ellipse(p - new V2(0, -0.78), 0.11, 0.17);
            return Math.Min(Math.Max(Math.Min(body, fins), -window), flame);
        }

        private static double Factory(V2 p)
        {
            // Walls with a saw-tooth roof, and a chimney on the left.
            double walls = Box(p, new V2(0, -0.45), 0.9, 0.38, 0.04);
            double roof = 1e9;
            for (int i = 0; i < 3; i++)
            {
                double x0 = -0.9 + i * 0.6;
                roof = Math.Min(roof, Polygon(p, new V2(x0, -0.1), new V2(x0 + 0.6, -0.1), new V2(x0 + 0.6, 0.28)));
            }
            double chimney = Box(p, new V2(-0.7, 0.3), 0.12, 0.48, 0.02);
            double building = Math.Min(Math.Min(walls, roof), chimney);
            double windows = 1e9;
            for (int i = 0; i < 3; i++) windows = Math.Min(windows, Box(p, new V2(-0.55 + i * 0.55, -0.42), 0.13, 0.13, 0.02));
            return Math.Max(building, -windows);
        }

        private static double Floppy(V2 p)
        {
            // A disk: body with a cut corner, a shutter at the top and a label below.
            double body = Math.Max(Box(p, new V2(0, 0), 0.82, 0.82, 0.1), (p.X + p.Y) / Math.Sqrt(2) - 0.9);
            double shutter = Box(p, new V2(-0.05, 0.52), 0.42, 0.26, 0.04);
            double slot = Box(p, new V2(0.16, 0.52), 0.09, 0.16, 0.02);
            double label = Box(p, new V2(0, -0.38), 0.58, 0.36, 0.06);
            double cut = Math.Min(Math.Max(shutter, -slot), label);
            return Math.Max(body, -(cut + 0.0));
        }

        // ----- Shapes -------------------------------------------------------------------------------

        private static V2 Rotate(V2 p, double angle)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            return new V2(c * p.X - s * p.Y, s * p.X + c * p.Y);
        }

        private static double Circle(V2 p, double r) => p.Length - r;

        private static double Box(V2 p, V2 center, double halfX, double halfY, double radius)
        {
            double qx = Math.Abs(p.X - center.X) - halfX + radius;
            double qy = Math.Abs(p.Y - center.Y) - halfY + radius;
            double outside = new V2(Math.Max(qx, 0), Math.Max(qy, 0)).Length;
            return outside + Math.Min(Math.Max(qx, qy), 0) - radius;
        }

        private static double Segment(V2 p, V2 a, V2 b)
        {
            var pa = p - a;
            var ba = b - a;
            double h = Math.Max(0, Math.Min(1, V2.Dot(pa, ba) / V2.Dot(ba, ba)));
            return (pa - ba * h).Length;
        }

        /// <summary>Close approximation of the distance to an ellipse with semi-axes a and b.</summary>
        private static double Ellipse(V2 p, double a, double b)
        {
            double k0 = new V2(p.X / a, p.Y / b).Length;
            double k1 = new V2(p.X / (a * a), p.Y / (b * b)).Length;
            if (k1 < 1e-12) return -Math.Min(a, b);
            return k0 * (k0 - 1) / k1;
        }

        private static double Polygon(V2 p, params V2[] v)
        {
            double d = V2.Dot(p - v[0], p - v[0]);
            double s = 1;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                var e = v[j] - v[i];
                var w = p - v[i];
                var b = w - e * Math.Max(0, Math.Min(1, V2.Dot(w, e) / V2.Dot(e, e)));
                d = Math.Min(d, V2.Dot(b, b));
                bool c1 = p.Y >= v[i].Y, c2 = p.Y < v[j].Y, c3 = e.X * w.Y > e.Y * w.X;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Math.Sqrt(d);
        }
    }
}

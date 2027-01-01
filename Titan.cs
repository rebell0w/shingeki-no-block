using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

/// <summary>The Colossal Titan from the game, from the chest up. art/titan.py takes it out of there. It moves by its own bones, all of it by the one number Now.</summary>
class Titan : Viewport3D
{
    /// <summary>Seconds from one roar to the next.</summary>
    public const double ROUND = 16;
    /// <summary>When the mouth opens for it.</summary>
    public const double YELL = 7.45;
    public Action Yells = delegate { };
    double last;
    const int CHEST = 2, NECK = 3, HEAD = 4, JAW = 5, RIGHT_ARM = 6, LEFT_ARM = 9, BONES = 16;

    public static readonly DependencyProperty NowProperty = DependencyProperty.Register("Now", typeof(double), typeof(Titan), new PropertyMetadata(-1.0, (titan, e) => ((Titan)titan).Pose((double)e.NewValue)));

    readonly int[] parent = new int[BONES];
    readonly double[,] offset = new double[BONES, 3], turn = new double[BONES, 3], pose = new double[BONES, 12];
    readonly byte[] boneA, boneB;
    readonly float[] pull, atA, atB, normalA, normalB;
    readonly ushort[] corners;
    readonly MeshGeometry3D skin = new MeshGeometry3D();
    readonly double jawUp, jawAhead;
    readonly MatrixTransform3D head = new MatrixTransform3D(), mouth = new MatrixTransform3D();
    readonly AmbientLight around = new AmbientLight();
    readonly DirectionalLight left = new DirectionalLight { Direction = new Vector3D(-.9, -.35, -.75) }, right = new DirectionalLight { Direction = new Vector3D(.9, -.35, -.75) },
        above = new DirectionalLight { Direction = new Vector3D(.1, -1, .55) }, front = new DirectionalLight { Direction = new Vector3D(.25, -.3, 1) };
    readonly RadialGradientBrush ember = new RadialGradientBrush(Color.FromRgb(255, 176, 90), Color.FromArgb(0, 255, 40, 10));

    public Titan(Stream file, ImageSource paint)
    {
        int count, quads, wide;
        using (var read = new BinaryReader(file))
        {
            count = read.ReadInt32();
            quads = read.ReadInt32();
            wide = read.ReadInt32();
            for (int i = 0; i < BONES; i++)
            {
                parent[i] = read.ReadInt32();
                for (int k = 0; k < 3; k++) offset[i, k] = read.ReadSingle();
            }
            boneA = read.ReadBytes(count);
            boneB = read.ReadBytes(count);
            pull = Floats(read, count);
            atA = Floats(read, count * 3);
            normalA = Floats(read, count * 3);
            atB = Floats(read, count * 3);
            normalB = Floats(read, count * 3);
            corners = new ushort[quads * 4];
            Buffer.BlockCopy(read.ReadBytes(quads * 8), 0, corners, 0, quads * 8);
        }
        jawUp = offset[JAW, 1];
        jawAhead = offset[JAW, 2];
        var where = new PointCollection(quads * 4);
        var triangles = new Int32Collection(quads * 6);
        double tall = Math.Ceiling(quads / (double)wide), edge = .03;
        for (int q = 0; q < quads; q++)
        {
            double x = q % wide, y = q / wide;
            for (int c = 0; c < 4; c++) where.Add(new Point((x + (c == 1 || c == 2 ? 1 - edge : edge)) / wide, (y + (c >= 2 ? 1 - edge : edge)) / tall));
            foreach (int c in new[] { 0, 1, 2, 0, 2, 3 }) triangles.Add(q * 4 + c);
        }
        where.Freeze();
        triangles.Freeze();
        skin.TextureCoordinates = where;
        skin.TriangleIndices = triangles;

        var body = new DiffuseMaterial(new ImageBrush(paint) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 1), TileMode = TileMode.Tile });
        var all = new Model3DGroup();
        foreach (Model3D one in new Model3D[] { around, left, right, above, front, new GeometryModel3D(skin, body) { BackMaterial = body } }) all.Children.Add(one);
        foreach (int side in new[] { -1, 1 }) all.Children.Add(new GeometryModel3D(Plate(side * .047, .122, -.106, .024, .017), new EmissiveMaterial(ember)) { BackMaterial = new EmissiveMaterial(ember), Transform = head });
        var dark = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(26, 4, 5)));
        all.Children.Add(new GeometryModel3D(Plate(0, -.012, -.080, .076, .040), dark) { BackMaterial = dark, Transform = mouth });
        // Strands from the cheeks to the jaw.
        var strand = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(150, 26, 22)));
        foreach (double x in new[] { -.071, -.056, .056, .071 }) all.Children.Add(new GeometryModel3D(Plate(x, -.012, -.084, .0048, .040), strand) { BackMaterial = strand, Transform = mouth });
        Children.Add(new ModelVisual3D { Content = all });
        Camera = new PerspectiveCamera(new Point3D(0, 2.67, -5), new Vector3D(0, 0, 1), new Vector3D(0, 1, 0), 18.5) { NearPlaneDistance = 3, FarPlaneDistance = 7 };
        ClipToBounds = false;
        Pose(0);
    }

    static float[] Floats(BinaryReader read, int count)
    {
        var all = new float[count];
        Buffer.BlockCopy(read.ReadBytes(count * 4), 0, all, 0, count * 4);
        return all;
    }

    /// <summary>A flat piece that rides on the head: the glow in a socket, the dark of the mouth.</summary>
    static MeshGeometry3D Plate(double x, double y, double z, double wide, double high)
    {
        var plate = new MeshGeometry3D();
        foreach (var c in new[] { new Point(-1, 1), new Point(1, 1), new Point(1, -1), new Point(-1, -1) })
        {
            plate.Positions.Add(new Point3D(x + c.X * wide, y + c.Y * high, z));
            plate.TextureCoordinates.Add(new Point((c.X + 1) / 2, (1 - c.Y) / 2));
        }
        plate.TriangleIndices = new Int32Collection(new[] { 0, 1, 2, 0, 2, 3 });
        return plate;
    }

    /// <summary>What a value is now, from pairs of a second and what it is then, with every stop taken softly.</summary>
    static double Key(double now, params double[] pairs)
    {
        for (int i = 2; i < pairs.Length; i += 2)
            if (now < pairs[i])
            {
                double far = (now - pairs[i - 2]) / (pairs[i] - pairs[i - 2]);
                return pairs[i - 1] + (pairs[i + 1] - pairs[i - 1]) * far * far * (3 - 2 * far);
            }
        return pairs[pairs.Length - 1];
    }

    static Color Shade(double r, double g, double b, double much)
    {
        return Color.FromRgb((byte)Math.Min(255, r * much), (byte)Math.Min(255, g * much), (byte)Math.Min(255, b * much));
    }

    void Pose(double now)
    {
        if (last % ROUND < YELL && now % ROUND >= YELL && now > last) Yells();
        last = now;
        double t = now % ROUND, breath = Math.Sin(now * Math.PI / 2), drift = Math.Sin(now * Math.PI / 4 + 1);
        double roar = Key(t, 0, 0, 7.3, 0, 8.0, 1, 10.2, .9, 11.3, 0), shake = roar * Math.Sin(now * 41) * .010;
        Array.Clear(turn, 0, turn.Length);
        turn[CHEST, 0] = Key(t, 0, .04, 5.6, .03, 7.2, -.07, 8.0, .11, 10.3, .09, 12.2, .03, 16, .04) + breath * .016;
        turn[CHEST, 1] = Key(t, 0, 0, 2, .05, 4.6, .05, 6.4, 0, 11.2, 0, 13, -.05, 14.8, -.05, 16, 0);
        turn[NECK, 0] = -.03 - breath * .010 + Key(t, 0, 0, 7.2, .04, 8.1, -.10, 10.3, -.08, 11.8, 0);
        turn[HEAD, 0] = Key(t, 0, 0, 5.4, .03, 7.2, .20, 8.1, -.20, 10.3, -.15, 11.7, .06, 16, 0) - breath * .012 + shake;
        turn[HEAD, 1] = Key(t, 0, 0, 1.7, .30, 4.4, .33, 6.3, 0, 11.2, 0, 12.9, -.32, 14.6, -.29, 16, 0) + drift * .015 + shake * .8;
        turn[HEAD, 2] = Key(t, 0, 0, 2.2, .06, 4.4, .05, 6.3, 0, 11.4, 0, 13.4, -.07, 14.6, -.05, 16, 0) + shake * .5;
        turn[JAW, 0] = Key(t, 0, .02, 5.2, .02, 7.2, .04, 7.9, .30, 10.1, .26, 11.2, .02) + breath * .012 + shake * 2;
        // It opens down and forward: on a hinge alone the chin would sink into the throat.
        double open = Key(t, 0, 0, 7.2, 0, 7.9, 1, 10.1, .88, 11.2, 0);
        offset[JAW, 1] = jawUp - .034 * open;
        offset[JAW, 2] = jawAhead - .035 * open;
        double lift = Key(t, 0, 0, 5.6, 0, 7.2, .10, 8.2, .02, 10.3, .03, 12, 0) + breath * .022;
        turn[RIGHT_ARM, 2] = .10 + lift;
        turn[LEFT_ARM, 2] = -.10 - lift;

        for (int i = 0; i < BONES; i++) Settle(i);
        int count = pull.Length;
        var points = new Point3D[count];
        var normals = new Vector3D[count];
        for (int i = 0; i < count; i++)
        {
            double w = pull[i], x = 0, y = 0, z = 0, nx = 0, ny = 0, nz = 0;
            Hang(boneA[i], atA, normalA, i, w, ref x, ref y, ref z, ref nx, ref ny, ref nz);
            if (w < 1) Hang(boneB[i], atB, normalB, i, 1 - w, ref x, ref y, ref z, ref nx, ref ny, ref nz);
            points[i] = new Point3D(x, -y, z);  // models hang upside down in the game
            normals[i] = new Vector3D(nx, -ny, nz);
        }
        var all = new Point3DCollection(corners.Length);
        var away = new Vector3DCollection(corners.Length);
        foreach (ushort corner in corners) { all.Add(points[corner]); away.Add(normals[corner]); }
        all.Freeze();
        away.Freeze();
        skin.Positions = all;
        skin.Normals = away;

        int h = HEAD;
        head.Matrix = new Matrix3D(pose[h, 0], -pose[h, 4], pose[h, 8], 0, -pose[h, 1], pose[h, 5], -pose[h, 9], 0, pose[h, 2], -pose[h, 6], pose[h, 10], 0, pose[h, 3], -pose[h, 7], pose[h, 11], 1);
        Matrix3D gape = head.Matrix;
        gape.ScaleAtPrepend(new Vector3D(1, Math.Max(.01, open), 1), new Point3D(0, .028, 0));
        mouth.Matrix = gape;
        double fire = 1 + .10 * Math.Sin(now * 5.1) * Math.Sin(now * 3.3) + roar * .45;
        around.Color = Shade(58, 44, 41, fire);
        left.Color = Shade(255, 104, 52, .80 * fire);
        right.Color = Shade(255, 104, 52, .80 * fire);
        above.Color = Shade(150, 128, 116, 1);
        front.Color = Shade(112, 100, 93, 1);
        ember.Opacity = Math.Min(1, .34 + .10 * Math.Sin(now * 2.3) + roar);
    }

    /// <summary>Where a bone is: turned about its own joint, on top of whatever carries it.</summary>
    void Settle(int bone)
    {
        double sx = Math.Sin(turn[bone, 0]), cx = Math.Cos(turn[bone, 0]), sy = Math.Sin(turn[bone, 1]), cy = Math.Cos(turn[bone, 1]), sz = Math.Sin(turn[bone, 2]), cz = Math.Cos(turn[bone, 2]);
        double[] own = { cz * cy, cz * sy * sx - sz * cx, cz * sy * cx + sz * sx, offset[bone, 0], sz * cy, sz * sy * sx + cz * cx, sz * sy * cx - cz * sx, -offset[bone, 1], -sy, cy * sx, cy * cx, offset[bone, 2] };
        int over = parent[bone];
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 4; c++)
                pose[bone, r * 4 + c] = over < 0 ? own[r * 4 + c] : pose[over, r * 4] * own[c] + pose[over, r * 4 + 1] * own[4 + c] + pose[over, r * 4 + 2] * own[8 + c] + (c == 3 ? pose[over, r * 4 + 3] : 0);
    }

    void Hang(int bone, float[] at, float[] normal, int i, double w, ref double x, ref double y, ref double z, ref double nx, ref double ny, ref double nz)
    {
        i *= 3;
        double a = at[i], b = -at[i + 1], c = at[i + 2], d = normal[i], e = -normal[i + 1], f = normal[i + 2];
        x += w * (pose[bone, 0] * a + pose[bone, 1] * b + pose[bone, 2] * c + pose[bone, 3]);
        y += w * (pose[bone, 4] * a + pose[bone, 5] * b + pose[bone, 6] * c + pose[bone, 7]);
        z += w * (pose[bone, 8] * a + pose[bone, 9] * b + pose[bone, 10] * c + pose[bone, 11]);
        nx += w * (pose[bone, 0] * d + pose[bone, 1] * e + pose[bone, 2] * f);
        ny += w * (pose[bone, 4] * d + pose[bone, 5] * e + pose[bone, 6] * f);
        nz += w * (pose[bone, 8] * d + pose[bone, 9] * e + pose[bone, 10] * f);
    }
}

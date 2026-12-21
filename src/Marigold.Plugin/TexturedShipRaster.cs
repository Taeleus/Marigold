using System;
using System.Collections.Generic;

namespace Marigold
{
    internal struct ShipProjection
    {
        public Point3 X, Y, Z;
        public double Zoom;

        public Point3 Project(Point3 p)
        {
            return new Point3(
                p.X * X.X + p.Y * Y.X + p.Z * Z.X,
                p.X * X.Y + p.Y * Y.Y + p.Z * Z.Y,
                p.X * X.Z + p.Y * Y.Z + p.Z * Z.Z);
        }

        public bool SameView(ShipProjection other)
        {
            return X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z) && Zoom == other.Zoom;
        }
    }

    internal sealed class TexturedShipImage
    {
        public ShipProjection View;
        public Box3 Bounds;
        public int Size, RequestedSize;
        public bool Expanded;
        public byte[] Pixels;
        // Filled only when the raster has an Inspection attached: the model part drawn at each pixel, or -1.
        public int[] PartIds;
        // Projected depth in ship-radius units. Open pixels are negative infinity.
        public float[] Depth;
        public string Status;
        public string Caption;
        public TexturedShipFilter Filter;
    }

    internal sealed class TexturedShipFilter
    {
        public static readonly string DefaultStyles = DisplayFilter.DefaultStyles;
        public readonly string Category, State, Styles;
        public readonly uint? MonochromeColor;
        public readonly byte ContextAlpha;
        public readonly int ClassificationRevision;
        public readonly BlockSample[] Current, Baseline;

        public TexturedShipFilter(string category, string state, string styles, byte contextAlpha,
            BlockSample[] current, BlockSample[] baseline, uint? monochromeColor = null)
        {
            MonochromeColor = monochromeColor;
            Category = category;
            State = state;
            Styles = styles;
            ContextAlpha = contextAlpha;
            ClassificationRevision = DisplayFilter.ClassificationRevision;
            Current = current;
            Baseline = baseline;
        }

        public byte[] PartAlphas(TexturedShipMesh.ModelPart[] parts)
        {
            if (Category == "all" && State == "all" && Styles == DefaultStyles)
                return null;

            var expected = new Dictionary<Point3, BlockSample>();
            if (State != "all" && Baseline != null)
                foreach (var block in Baseline)
                    expected[block.Position] = block;

            var alphas = new Dictionary<Point3, byte>();
            var categoryAlphas = new Dictionary<string, byte>();
            string visible = DisplayFilter.VisibleCategories(Category, Styles);
            foreach (var block in Current ?? Array.Empty<BlockSample>())
            {
                if (State != "all")
                {
                    var kind = Baseline == null ? ChangeKind.Hull
                        : expected.TryGetValue(block.Position, out var old)
                            ? SnapshotComparison.Classify(old, block) : ChangeKind.Added;
                    if (!DisplayFilter.StateMatches(kind, State))
                        continue;
                }

                if (!categoryAlphas.TryGetValue(block.Definition, out byte alpha))
                {
                    char style = DisplayFilter.Style(block.Definition, Styles);
                    alpha = style == '0' || (style == '4' && DisplayFilter.CategoryMatches(block.Definition, visible)) || visible == "none" ? (byte)0
                        : DisplayFilter.CategoryMatches(block.Definition, visible)
                            ? (style == '2' ? (byte)64 : (byte)255)
                            : ContextAlpha;
                    categoryAlphas.Add(block.Definition, alpha);
                }
                alphas[block.Position] = alpha;
            }

            var result = new byte[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (parts[i].BlockPosition is Point3 position && alphas.TryGetValue(position, out byte alpha))
                    result[i] = alpha;
            return result;
        }
    }

    // A small orthographic preview. All inputs are copied mesh data, so it can run off the game thread.
    // Optional extras for the inspector. Attach before Render. Without one the raster behaves exactly as before.
    internal sealed class RasterInspection
    {
        // Replaces the filter's part opacity when set. 255 is solid, less is faint context, 0 hides the part.
        public byte[] PartAlphas;
        // One entry per part. The top byte is the strength of the tint and the low three bytes are its RGB. Zero leaves the part alone.
        public uint[] PartTints;
        // Zero draws an orthographic picture. Otherwise the eye sits this many ship radii in front of the centre.
        public double EyeDistance;
        // Triangle pixels the picture may cost, hidden ones included. Zero keeps the HUD's budget.
        public int SampleBudget;
    }

    internal sealed class TexturedShipRaster
    {
        public RasterInspection Inspection;
        private const int TextureCacheLimit = 256;
        private const int DetailedTextureLimit = 96;
        private const int CompactSampleBudget = 2500000;
        private const int ExpandedSampleBudget = 4000000;
        private const float DepthTieTolerance = .002f; // In projected pixels.
        private static readonly byte[][] PremultipliedRgb = BuildPremultipliedRgb();
        private readonly Dictionary<string, TexturedShipTexture> textures = new Dictionary<string, TexturedShipTexture>(StringComparer.OrdinalIgnoreCase);
        private TexturedShipMesh filteredMesh;
        private TexturedShipFilter filter;
        private byte[] partAlphas;
        private bool hasVisibleParts;
        private float[] depth = new float[0];
        private Vertex[] projectedVertices = Array.Empty<Vertex>();
        private ViewPoint[] viewPoints = Array.Empty<ViewPoint>();

        private struct Vertex
        {
            // W is 1 divided by the perspective divisor, and 1 when the picture is orthographic.
            public float X, Y, Z, U, V, W;
        }

        private struct ViewPoint
        {
            public float X, Y, Z;
        }

        public TexturedShipImage Render(TexturedShipMesh mesh, Box3 bounds, ShipProjection view, int size,
            int preferredSize, TexturedShipFilter requestedFilter, bool expanded)
        {
            var image = new TexturedShipImage
            {
                Bounds = bounds, View = view, Filter = requestedFilter, Size = preferredSize > 0 ? preferredSize : size,
                RequestedSize = size, Expanded = expanded
            };
            try
            {
                if (filteredMesh != mesh || filter != requestedFilter)
                {
                    partAlphas = requestedFilter.PartAlphas(mesh.Parts);
                    filteredMesh = mesh;
                    filter = requestedFilter;
                }
                var probe = Inspection;
                if (probe?.PartAlphas != null)
                {
                    if (probe.PartAlphas.Length != mesh.Parts.Length) throw new ArgumentException("Part opacity does not match the model.");
                    partAlphas = probe.PartAlphas;
                    filteredMesh = null;
                }
                hasVisibleParts = partAlphas == null || Array.Exists(partAlphas, alpha => alpha > 0);
                if (!hasVisibleParts)
                {
                    image.Pixels = new byte[image.Size * image.Size * 4];
                    image.Status = "No textured surfaces visible with the current filters.";
                    return image;
                }

                int initialSize = image.Size;
                int lastAttempt = expanded ? 4 : 3;
                for (int attempt = 0; ; attempt++)
                {
                    if (Draw(mesh, image, out bool overBudget) || !overBudget || attempt == lastAttempt || image.Size <= 80)
                        break;
                    // Expanded views get a final small fallback when the ordinary reductions are still too large.
                    int nextSize = Math.Max(80, attempt == 0 ? initialSize * 3 / 4
                        : attempt == 1 ? initialSize / 2 : attempt == 2 ? initialSize / 4 : 96);
                    if (nextSize >= image.Size)
                        break;
                    image.Size = nextSize;
                }
                if (image.Pixels != null && image.Size < image.RequestedSize)
                    image.Status += " Preview resolution reduced to fit the drawing budget.";
            }
            catch (Exception e)
            {
                image.Pixels = null;
                image.Depth = null;
                image.Status = "Textured ship unavailable: " + e.Message;
            }
            return image;
        }

        private bool Draw(TexturedShipMesh mesh, TexturedShipImage image, out bool overBudget)
        {
            overBudget = false;
            int size = image.Size;
            int count = size * size;
            if (depth.Length != count)
                depth = new float[count];
            for (int i = 0; i < depth.Length; i++)
                depth[i] = float.NegativeInfinity;

            var pixels = new byte[count * 4];
            var probe = Inspection;
            int[] ids = null;
            if (probe != null)
            {
                ids = new int[count];
                for (int i = 0; i < ids.Length; i++)
                    ids[i] = -1;
                if (probe.PartTints != null && probe.PartTints.Length != mesh.Parts.Length)
                    throw new ArgumentException("Part tints do not match the model.");
            }
            var tints = probe?.PartTints;
            var min = image.Bounds.Min;
            var max = image.Bounds.Max;
            var center = new Point3((min.X + max.X) / 2, (min.Y + max.Y) / 2, (min.Z + max.Z) / 2);
            double dx = max.X - min.X, dy = max.Y - min.Y, dz = max.Z - min.Z;
            double radius = Math.Max(.5, Math.Sqrt(dx * dx + dy * dy + dz * dz) / 2);
            var view = image.View;
            float half = size * .5f;
            float scale = (float)(half * view.Zoom / radius);
            var vertices = mesh.Vertices;
            if (projectedVertices.Length < vertices.Length)
                projectedVertices = new Vertex[vertices.Length];
            var projected = projectedVertices;
            bool perspective = probe != null && probe.EyeDistance > 0;
            double eye = perspective ? probe.EyeDistance * radius : 0;
            if (perspective && viewPoints.Length < vertices.Length)
                viewPoints = new ViewPoint[vertices.Length];
            var points = viewPoints;
            var axisX = view.X;
            var axisY = view.Y;
            var axisZ = view.Z;
            for (int i = 0; i < vertices.Length; i++)
            {
                var vertex = vertices[i];
                double x = vertex.Position.X - center.X;
                double y = vertex.Position.Y - center.Y;
                double z = vertex.Position.Z - center.Z;
                if (perspective)
                {
                    float vx = (float)(x * axisX.X + y * axisY.X + z * axisZ.X) * scale;
                    float vy = (float)(x * axisX.Y + y * axisY.Y + z * axisZ.Y) * scale;
                    float vz = (float)(x * axisX.Z + y * axisY.Z + z * axisZ.Z) * scale;
                    // Points can never reach the eye, but a bad pan could bring them close. Keep the divisor positive.
                    float distance = (float)(eye * scale);
                    float divisor = Math.Max(.05f, (distance - vz) / distance);
                    float inverse = 1 / divisor;
                    points[i] = new ViewPoint { X = vx, Y = vy, Z = vz };
                    // Nearer surfaces have a larger 1/divisor, so the usual larger-is-nearer depth test still works.
                    projected[i] = new Vertex
                    {
                        X = half + vx * inverse,
                        Y = half - vy * inverse,
                        Z = scale * inverse,
                        U = vertex.Uv.X,
                        V = vertex.Uv.Y,
                        W = inverse
                    };
                    continue;
                }
                projected[i] = new Vertex
                {
                    X = half + (float)(x * axisX.X + y * axisY.X + z * axisZ.X) * scale,
                    Y = half - (float)(x * axisX.Y + y * axisY.Y + z * axisZ.Y) * scale,
                    Z = (float)(x * axisX.Z + y * axisY.Z + z * axisZ.Z) * scale,
                    U = vertex.Uv.X,
                    V = vertex.Uv.Y,
                    W = 1
                };
            }

            int samples = probe != null && probe.SampleBudget > 0 ? probe.SampleBudget
                : image.Expanded ? ExpandedSampleBudget : CompactSampleBudget;
            var monochrome = filter.MonochromeColor;
            bool foundTexture = false;
            bool foundColorPath = false;
            bool usedPaintFallback = false;
            bool drewSurface = false;
            string lastPath = null;
            TexturedShipTexture texture = null;
            foreach (var triangle in mesh.Triangles)
            {
                byte alpha = partAlphas == null ? (byte)255 : partAlphas[triangle.Part];
                if (alpha == 0)
                    continue;

                var a = projected[triangle.A];
                var b = projected[triangle.B];
                var c = projected[triangle.C];
                float abX = b.X - a.X, abY = b.Y - a.Y, abZ = b.Z - a.Z;
                float acX = c.X - a.X, acY = c.Y - a.Y, acZ = c.Z - a.Z;
                float area = abX * acY - abY * acX;
                if (Math.Abs(area) < .002f)
                    continue;

                // Samples are at pixel centers. Clip first so integer truncation floors the upper bounds.
                float minX = Math.Max(0f, Math.Min(a.X, Math.Min(b.X, c.X)) - .5f);
                float maxX = Math.Min(size - 1f, Math.Max(a.X, Math.Max(b.X, c.X)) - .5f);
                float minY = Math.Max(0f, Math.Min(a.Y, Math.Min(b.Y, c.Y)) - .5f);
                float maxY = Math.Min(size - 1f, Math.Max(a.Y, Math.Max(b.Y, c.Y)) - .5f);
                if (minX > maxX || minY > maxY)
                    continue;
                int x0 = (int)minX, x1 = (int)maxX;
                int y0 = (int)minY, y1 = (int)maxY;
                if (x0 < minX)
                    x0++;
                if (y0 < minY)
                    y0++;
                if (x0 > x1 || y0 > y1)
                    continue;

                samples -= (x1 - x0 + 1) * (y1 - y0 + 1);
                if (samples < 0)
                {
                    overBudget = true;
                    image.Status = "Textured ship exceeded the preview drawing budget. Zoom out or use Wireframe.";
                    return false;
                }

                if (!monochrome.HasValue && triangle.ColorTexture != lastPath)
                {
                    lastPath = triangle.ColorTexture;
                    texture = GetTexture(lastPath);
                    foundColorPath |= !string.IsNullOrEmpty(lastPath);
                }
                float light;
                if (perspective)
                {
                    // Shade by the surface's angle to the viewer in view space, not by the squashed screen triangle.
                    var va = points[triangle.A];
                    var vb = points[triangle.B];
                    var vc = points[triangle.C];
                    float ux = vb.X - va.X, uy = vb.Y - va.Y, uz = vb.Z - va.Z;
                    float wx = vc.X - va.X, wy = vc.Y - va.Y, wz = vc.Z - va.Z;
                    float cx = uy * wz - uz * wy, cy = uz * wx - ux * wz, cz = ux * wy - uy * wx;
                    float length = (float)Math.Sqrt(cx * cx + cy * cy + cz * cz);
                    light = .60f + .40f * (length > 0 ? Math.Abs(cz) / length : 1f);
                }
                else
                {
                    float nx = abY * acZ - abZ * acY;
                    float ny = abZ * acX - abX * acZ;
                    light = .60f + .40f * Math.Abs(area) / (float)Math.Sqrt(nx * nx + ny * ny + area * area);
                }
                if (DrawTriangle(a, b, c, x0, x1, y0, y1, area, texture, monochrome ?? triangle.PaintRgb, light, alpha, size, pixels,
                    triangle.Part, ids, tints == null ? 0u : tints[triangle.Part], perspective))
                {
                    drewSurface = true;
                    foundTexture |= texture != null;
                    usedPaintFallback |= texture == null;
                }
            }

            if (!drewSurface && partAlphas == null)
            {
                image.Status = "No textured ship surfaces are visible at this angle and zoom.";
                return false;
            }

            if (!drewSurface)
                image.Status = "No textured surfaces visible with the current filters.";
            else if (monochrome.HasValue)
                image.Status = "Monochrome ship.";
            else if (!foundTexture)
            {
                image.Caption = "Painted model";
                image.Status = foundColorPath
                    ? "Painted ship model (no color texture could be sampled for visible surfaces)."
                    : "Painted ship model (no color texture paths found for visible meshes).";
            }
            else
            {
                image.Caption = mesh.SimplifiedModels > 0 ? "Some painted shapes" : null;
                image.Status = usedPaintFallback ? "Textured ship (paint used on surfaces with unavailable textures)." : "Textured ship.";
            }
            if (mesh.ReducedModels > 0)
                image.Status += " " + mesh.ReducedModels + " parts use reduced meshes.";
            if (mesh.SimplifiedModels > 0)
                image.Status += " " + mesh.SimplifiedModels + (monochrome.HasValue ? " parts use simplified shapes." : " parts use painted shapes.");
            if (!string.IsNullOrEmpty(mesh.SimplificationReason))
                image.Status += " " + mesh.SimplificationReason;

            // Convert pixel depth to the schematic's normalized coordinates and
            // give the finished image ownership before the next frame can draw.
            float normalizeDepth = (float)(2 / (size * view.Zoom));
            for (int i = 0; i < depth.Length; i++)
                depth[i] *= normalizeDepth;
            image.Depth = depth;
            depth = Array.Empty<float>();
            image.Pixels = pixels;
            image.PartIds = ids;
            return true;
        }

        private TexturedShipTexture GetTexture(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            TexturedShipTexture texture;
            if (textures.TryGetValue(path, out texture))
                return texture;
            if (textures.Count >= TextureCacheLimit)
                return null;
            // Keep sharper mips for ordinary ships while bounding the decoded cache on diverse grids.
            TexturedShipTexture.TryLoad(path, out texture, textures.Count < DetailedTextureLimit ? 256 : 128);
            textures.Add(path, texture);
            return texture;
        }

        private bool DrawTriangle(Vertex a, Vertex b, Vertex c, int x0, int x1, int y0, int y1, float area,
            TexturedShipTexture texture, uint paint, float light, byte alpha, int size, byte[] pixels,
            int part, int[] ids, uint tint, bool perspective)
        {
            float invArea = 1 / area;
            float dBx = (c.Y - a.Y) * invArea, dBy = (a.X - c.X) * invArea;
            float dCx = (a.Y - b.Y) * invArea, dCy = (b.X - a.X) * invArea;
            float abZ = b.Z - a.Z, acZ = c.Z - a.Z;
            if (texture != null)
            {
                // Keep UVs unwrapped here. Tiled coordinates wrap only when sampling a texel.
                float abU = b.U - a.U, acU = c.U - a.U;
                float abV = b.V - a.V, acV = c.V - a.V;
                texture = texture.SelectMip(abU * dBx + acU * dCx, abV * dBx + acV * dCx,
                    abU * dBy + acU * dCy, abV * dBy + acV * dCy);
            }
            float red = ((paint >> 16) & 255) / 255f;
            float green = ((paint >> 8) & 255) / 255f;
            float blue = (paint & 255) / 255f;
            float texRed = (.25f + .75f * red) * light;
            float texGreen = (.25f + .75f * green) * light;
            float texBlue = (.25f + .75f * blue) * light;
            bool drewPixel = false;
            bool focused = alpha == 255;
            var premultiplied = focused ? null : PremultipliedRgb[alpha];
            for (int y = y0; y <= y1; y++)
            {
                float localX = x0 + .5f - a.X, localY = y + .5f - a.Y;
                float wb = localX * dBx + localY * dBy;
                float wc = localX * dCx + localY * dCy;
                for (int x = x0; x <= x1; x++, wb += dBx, wc += dCx)
                {
                    float wa = 1 - wb - wc;
                    if (wa < -.00001f || wb < -.00001f || wc < -.00001f)
                        continue;
                    float z = a.Z + wb * abZ + wc * acZ;
                    int pixel = y * size + x;
                    int offset = pixel * 4;
                    // Keep full-strength surfaces visible through faint context.
                    bool previousFocused = partAlphas == null || pixels[offset + 3] == 255;
                    // Let the first surface win a depth tie so coplanar faces do not trade pixels.
                    if (focused == previousFocused ? z <= depth[pixel] + DepthTieTolerance : previousFocused)
                        continue;
                    depth[pixel] = z;
                    drewPixel = true;
                    if (texture == null)
                    {
                        pixels[offset] = (byte)(255 * red * light);
                        pixels[offset + 1] = (byte)(255 * green * light);
                        pixels[offset + 2] = (byte)(255 * blue * light);
                    }
                    else
                    {
                        float u, v;
                        if (perspective)
                        {
                            // Texture coordinates are linear in the scene, not on screen. Weight them by 1/divisor.
                            float ia = wa * a.W, ib = wb * b.W, ic = wc * c.W, inverse = 1 / (ia + ib + ic);
                            u = (ia * a.U + ib * b.U + ic * c.U) * inverse;
                            v = (ia * a.V + ib * b.V + ic * c.V) * inverse;
                        }
                        else
                        {
                            u = wa * a.U + wb * b.U + wc * c.U;
                            v = wa * a.V + wb * b.V + wc * c.V;
                        }
                        uint rgb = texture.Sample(u, v);
                        pixels[offset] = (byte)(((rgb >> 16) & 255) * texRed);
                        pixels[offset + 1] = (byte)(((rgb >> 8) & 255) * texGreen);
                        pixels[offset + 2] = (byte)((rgb & 255) * texBlue);
                    }
                    if (tint != 0)
                    {
                        float strength = (tint >> 24) / 255f, keep = 1 - strength, mix = strength * light * 255f;
                        pixels[offset] = (byte)Math.Min(255f, pixels[offset] * keep + ((tint >> 16) & 255) / 255f * mix);
                        pixels[offset + 1] = (byte)Math.Min(255f, pixels[offset + 1] * keep + ((tint >> 8) & 255) / 255f * mix);
                        pixels[offset + 2] = (byte)Math.Min(255f, pixels[offset + 2] * keep + (tint & 255) / 255f * mix);
                    }
                    if (ids != null)
                        ids[pixel] = part;
                    if (premultiplied != null)
                    {
                        pixels[offset] = premultiplied[pixels[offset]];
                        pixels[offset + 1] = premultiplied[pixels[offset + 1]];
                        pixels[offset + 2] = premultiplied[pixels[offset + 2]];
                    }
                    pixels[offset + 3] = alpha;
                }
            }
            return drewPixel;
        }

        private static byte[][] BuildPremultipliedRgb()
        {
            // Generated RGBA textures are sampled as sRGB, then blended as premultiplied color.
            var table = new byte[255][];
            var linear = new double[256];
            for (int i = 0; i < linear.Length; i++)
            {
                double rgb = i / 255.0;
                linear[i] = rgb <= .04045 ? rgb / 12.92 : Math.Pow((rgb + .055) / 1.055, 2.4);
            }
            for (int alpha = 0; alpha < table.Length; alpha++)
            {
                var row = table[alpha] = new byte[256];
                for (int rgb = 0; rgb < row.Length; rgb++)
                {
                    double value = linear[rgb] * (alpha / 255.0);
                    double encoded = value <= .0031308 ? 12.92 * value : 1.055 * Math.Pow(value, 1.0 / 2.4) - .055;
                    row[rgb] = (byte)Math.Round(encoded * 255);
                }
            }
            return table;
        }
    }
}

using OpenTK.Graphics.OpenGL4;
using SyncCity.Core;
using SyncCity.Models;

namespace SyncCity.Graphics
{
    /// <summary>
    /// OpenGL "cyberpunk terminal" renderer for the GLWpfControl Thread Monitor overlay.
    ///
    /// Renders the Resource Allocation Graph in real-time:
    ///   • Concentric cyan grid rings  (radar aesthetic)
    ///   • Animated sweep line
    ///   • Building nodes at N/E/S/W  (colour = free/locked/deadlocked)
    ///   • Car/Thread nodes in inner ring (colour = thread state)
    ///   • RAG edges:
    ///       Green  = car HOLDS building lock
    ///       Orange = car is WAITING for building lock
    ///       Red    = car is DEADLOCKED
    ///
    /// Vertex layout: [x, y, r, g, b, a]  →  6 floats, stride 24 bytes.
    /// Two GL draw passes: GL_LINES then GL_POINTS (circular glow sprites).
    /// </summary>
    public sealed class RadarRenderer : IDisposable
    {
        // ── GL objects ────────────────────────────────────────────────────────
        private ShaderProgram? _shader;
        private int _vao, _vbo;

        // ── Animation ─────────────────────────────────────────────────────────
        private double _time;

        // ── Radar layout constants ─────────────────────────────────────────────
        private const float OuterR    = 0.80f;  // building node ring radius
        private const float InnerR    = 0.42f;  // car node ring radius
        private const int   CircleSeg = 64;     // line segments per ring
        private const int   Stride    = 6;      // floats per vertex

        // Building angles: N(top), E(right), S(bottom), W(left) in degrees
        private static readonly float[] BuildingAngDegs = { 90f, 0f, 270f, 180f };

        // ── Colour palette ────────────────────────────────────────────────────
        private static float[] Grid(float a)  => [0f, 0.95f, 0.7f, a];
        private static float[] Sweep()         => [0f, 1f, 0.5f, 0.92f];
        private static float[] FreeNode()      => [0.55f, 0.9f, 1.0f, 1.0f];
        private static float[] LockedNode()    => [1.0f, 0.85f, 0.08f, 1.0f];
        private static float[] DeadNode()      => [1.0f, 0.12f, 0.12f, 1.0f];
        private static float[] HoldEdge()      => [0.15f, 1.0f, 0.25f, 0.72f];
        private static float[] WaitEdge()      => [1.0f, 0.50f, 0.0f,  0.78f];
        private static float[] DeadEdge()      => [1.0f, 0.10f, 0.10f, 0.90f];

        // ── Init ──────────────────────────────────────────────────────────────
        public void Initialize()
        {
            _shader = new ShaderProgram(ShaderSources.RadarVert, ShaderSources.RadarFrag);

            _vao = GL.GenVertexArray();
            _vbo = GL.GenBuffer();

            GL.BindVertexArray(_vao);
            GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
            // Reserve 256 KB — enough for hundreds of car nodes + edges
            GL.BufferData(BufferTarget.ArrayBuffer, 262144, IntPtr.Zero,
                          BufferUsageHint.StreamDraw);

            const int stride = Stride * sizeof(float);
            GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, stride, 0);
            GL.EnableVertexAttribArray(0);
            GL.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, stride,
                                   2 * sizeof(float));
            GL.EnableVertexAttribArray(1);

            GL.BindVertexArray(0);

            GL.Enable(EnableCap.ProgramPointSize);  // allow vertex shader to set gl_PointSize
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        }

        // ── Per-frame render ──────────────────────────────────────────────────
        public void Render(double deltaSeconds, SimulationState? state, float aspect)
        {
            if (_shader == null) return;
            _time += deltaSeconds;

            GL.ClearColor(0.01f, 0.03f, 0.06f, 1f);
            GL.Clear(ClearBufferMask.ColorBufferBit);

            float arInv = aspect > 0.001f ? 1f / aspect : 1f;  // Y correction for non-square control

            var lines = new List<float>(4096);   // [x,y,r,g,b,a] pairs
            var dots  = new List<float>(512);    // same layout

            // ── 1. Concentric radar rings ──────────────────────────────────────
            foreach (float r in new[] { 0.25f, 0.50f, OuterR - 0.05f, OuterR + 0.05f })
                AddCircle(lines, r, arInv, Grid(r < 0.6f ? 0.10f : 0.18f));

            // ── 2. Crosshairs ──────────────────────────────────────────────────
            AddLine(lines, -1f, 0f,    1f, 0f,     Grid(0.07f));
            AddLine(lines,  0f, -arInv, 0f, arInv, Grid(0.07f));

            // ── 3. Animated sweep line + fade trail ───────────────────────────
            float sweep = (float)(_time * 0.55 * Math.PI * 2);
            AddLine(lines, 0f, 0f,
                    MathF.Cos(sweep) * (OuterR + 0.06f),
                    MathF.Sin(sweep) * (OuterR + 0.06f) * arInv,
                    Sweep());

            for (int t = 1; t <= 5; t++)
            {
                float a2 = sweep - t * 0.05f;
                float tr = OuterR * (1f - t * 0.06f);
                AddLine(lines, 0f, 0f,
                        MathF.Cos(a2) * tr,
                        MathF.Sin(a2) * tr * arInv,
                        [0f, 1f, 0.5f, Math.Max(0f, 0.40f - t * 0.07f)]);
            }

            // Precompute building node positions
            var buildingPos = new Dictionary<int, (float x, float y)>();

            if (state != null)
            {
                // ── 4. Building nodes ──────────────────────────────────────────
                int bIdx = 0;
                foreach (var b in state.Buildings.Values)
                {
                    float ang = bIdx < BuildingAngDegs.Length
                        ? MathF.PI / 180f * BuildingAngDegs[bIdx] : 0f;
                    float bx = MathF.Cos(ang) * OuterR;
                    float by = MathF.Sin(ang) * OuterR * arInv;
                    buildingPos[b.Id] = (bx, by);

                    float[] col = b.IsLocked
                        ? (state.IsDeadlocked && _time % 0.5 < 0.25f ? DeadNode() : LockedNode())
                        : FreeNode();

                    dots.AddRange([bx, by, col[0], col[1], col[2], col[3]]);
                    bIdx++;
                }

                // ── 5. Car nodes + RAG edges ───────────────────────────────────
                var liveCars = state.Cars.Values
                    .Where(c => c.State != CarState.Dead)
                    .ToArray();

                int bDotCount = dots.Count / Stride;  // building dot count before cars

                for (int i = 0; i < liveCars.Length; i++)
                {
                    var car = liveCars[i];
                    float carAng = i * (MathF.PI * 2f / MathF.Max(liveCars.Length, 1));
                    float cx = MathF.Cos(carAng) * InnerR;
                    float cy = MathF.Sin(carAng) * InnerR * arInv;

                    // Node colour by state
                    float[] nodeCol = car.State switch
                    {
                        CarState.Waiting    => [1.0f, 0.65f, 0.0f, 1.0f],
                        CarState.Locked     => [0.2f, 1.0f,  0.2f, 1.0f],
                        CarState.Deadlocked => [1.0f, 0.1f,  0.1f, 1.0f],
                        _ => [car.ColorR, car.ColorG, car.ColorB, 1.0f]
                    };
                    dots.AddRange([cx, cy, nodeCol[0], nodeCol[1], nodeCol[2], nodeCol[3]]);

                    // RAG edges — one line per building relationship
                    foreach (var b in state.Buildings.Values)
                    {
                        if (!buildingPos.TryGetValue(b.Id, out var bp)) continue;

                        bool holds = car.HeldLockIds.Contains(b.Id);
                        bool wants = car.WaitingForBuildingId == b.Id;

                        if (holds && car.State == CarState.Deadlocked)
                            AddLine(lines, cx, cy, bp.x, bp.y, DeadEdge());
                        else if (holds)
                            AddLine(lines, cx, cy, bp.x, bp.y, HoldEdge());
                        else if (wants)
                            AddLine(lines, cx, cy, bp.x, bp.y, WaitEdge());
                    }
                }

                // ── Upload + draw ──────────────────────────────────────────────
                _shader.Use();

                // Pass 1: Lines
                Upload([.. lines]);
                _shader.SetInt("uIsPoint", 0);
                GL.BindVertexArray(_vao);
                GL.DrawArrays(PrimitiveType.Lines, 0, lines.Count / Stride);

                // Pass 2: Building dots (large sprites)
                Upload([.. dots]);
                _shader.SetFloat("uPointSize", 22f);
                _shader.SetInt("uIsPoint", 1);
                GL.DrawArrays(PrimitiveType.Points, 0, bDotCount);

                // Pass 3: Car dots (smaller sprites)
                int carDotCount = dots.Count / Stride - bDotCount;
                _shader.SetFloat("uPointSize", 13f);
                if (carDotCount > 0)
                    GL.DrawArrays(PrimitiveType.Points, bDotCount, carDotCount);

                GL.BindVertexArray(0);
                ShaderProgram.Unbind();
            }
        }

        // ── Geometry helpers ──────────────────────────────────────────────────
        private static void AddCircle(List<float> buf, float r, float arInv, float[] col)
        {
            for (int i = 0; i < CircleSeg; i++)
            {
                float a0 = i       * MathF.PI * 2f / CircleSeg;
                float a1 = (i + 1) * MathF.PI * 2f / CircleSeg;
                AddLine(buf,
                    MathF.Cos(a0) * r, MathF.Sin(a0) * r * arInv,
                    MathF.Cos(a1) * r, MathF.Sin(a1) * r * arInv, col);
            }
        }

        private static void AddLine(List<float> buf,
                                     float x0, float y0, float x1, float y1, float[] c)
        {
            buf.AddRange([x0, y0, c[0], c[1], c[2], c[3]]);
            buf.AddRange([x1, y1, c[0], c[1], c[2], c[3]]);
        }

        private void Upload(float[] data)
        {
            GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
            GL.BufferData(BufferTarget.ArrayBuffer,
                          data.Length * sizeof(float), data,
                          BufferUsageHint.StreamDraw);
        }

        // ── IDisposable ───────────────────────────────────────────────────────
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _shader?.Dispose();
            GL.DeleteVertexArray(_vao);
            GL.DeleteBuffer(_vbo);
            _disposed = true;
        }
    }
}

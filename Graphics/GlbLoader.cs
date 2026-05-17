using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Assimp;
using Assimp.Configs;
using WpfPoint3D  = System.Windows.Media.Media3D.Point3D;
using WpfVector3D = System.Windows.Media.Media3D.Vector3D;

namespace SyncCity.Graphics
{
    /// <summary>
    /// Converts GLB / GLTF files into WPF Model3DGroup objects via AssimpNet.
    ///
    /// ══════════════════════════════════════════════════════════════════════
    ///  FIXED ROOT CAUSES (vertex explosion / spaghetti mesh)
    /// ══════════════════════════════════════════════════════════════════════
    ///
    ///  ① PostProcessSteps.PreTransformVertices  (CRITICAL)
    ///     GLB is a scene GRAPH. Without this flag every mesh sits in its own
    ///     local node space, so body / wheels / glass all land at origin → explosion.
    ///     PreTransformVertices flattens the entire hierarchy into world-space vertices.
    ///
    ///  ② Bounding-box auto-scale + centering
    ///     Two-pass algorithm:
    ///       Pass 1 — compute (minX,maxX), (minY,maxY), (minZ,maxZ) across ALL meshes.
    ///       Pass 2 — transform every vertex:
    ///                  P' = (P − centroid) × (targetWorldSize / maxDim)
    ///     Result: model centred at origin, longest axis = targetWorldSize world units.
    ///
    ///  ③ flattenToGround = true  (for city-scale environments)
    ///     Instead of centring Y, maps the minimum Y to 0 so the model's
    ///     ground plane coincides with the simulation's Y = 0 ground plane.
    ///     Cars drive at Y ≈ 0, so the city streets land exactly where they should.
    ///
    ///  ④ BackMaterial = frontMaterial  (double-sided rendering)
    ///     WPF culls back faces by default.  Winding inconsistencies in exported
    ///     GLB files make random polygons invisible → "spaghetti" with holes.
    ///     Setting BackMaterial forces both faces to render, hiding all winding errors.
    ///
    ///  COORDINATE SYSTEMS
    ///  GLTF 2.0: Y-up right-handed  (Blender exports with automatic Y-up conversion)
    ///  WPF 3D  : Y-up right-handed  → direct X/Y/Z mapping, no axis swap.
    /// ══════════════════════════════════════════════════════════════════════
    /// </summary>
    public static class GlbLoader
    {
        /// <summary>
        /// Loads a GLB file and returns a normalised WPF Model3DGroup.
        /// </summary>
        /// <param name="path">Absolute path to the .glb file.</param>
        /// <param name="targetWorldSize">
        ///   The longest axis of the model will equal this many world units after loading.
        ///   • Car    → pass the desired car length in world units  (e.g. 1.5f)
        ///   • City   → pass the desired city width in world units  (e.g. 20f)
        /// </param>
        /// <param name="flattenToGround">
        ///   When TRUE  — maps the model's minimum Y to 0 (ground-plane aligned).
        ///                Use this for the city environment so streets sit at Y=0.
        ///   When FALSE — centres the model at Y=0 (good for cars, so rotation
        ///                pivots about the vehicle centre and the transform can
        ///                lift it by carSize/2 to sit just above the ground).
        /// </param>
        public static Model3DGroup? TryLoad(
            string path,
            float  targetWorldSize  = 1.0f,
            bool   flattenToGround  = false)
        {
            if (!File.Exists(path))
            {
                Debug.WriteLine($"[GlbLoader] Not found: {path}");
                return null;
            }

            try
            {
                using var ctx = new AssimpContext();
                ctx.SetConfig(new NormalSmoothingAngleConfig(66f));

                var scene = ctx.ImportFile(path,
                    PostProcessSteps.Triangulate           |  // ① all faces = triangles
                    PostProcessSteps.PreTransformVertices  |  // ② CRITICAL — flatten hierarchy
                    PostProcessSteps.JoinIdenticalVertices |  // ③ weld for smooth normals
                    PostProcessSteps.GenerateSmoothNormals |  // ④ gen normals if absent
                    PostProcessSteps.FlipUVs);                // ⑤ GLTF UV origin

                if (scene == null || !scene.HasMeshes)
                    return null;

                // ══ PASS 1: global bounding box across ALL meshes ═══════════════════
                float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
                float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;

                foreach (var mesh in scene.Meshes)
                    foreach (var v in mesh.Vertices)
                    {
                        if (v.X < minX) minX = v.X;  if (v.X > maxX) maxX = v.X;
                        if (v.Y < minY) minY = v.Y;  if (v.Y > maxY) maxY = v.Y;
                        if (v.Z < minZ) minZ = v.Z;  if (v.Z > maxZ) maxZ = v.Z;
                    }

                float cx      = (minX + maxX) * 0.5f;
                float cz      = (minZ + maxZ) * 0.5f;
                // flattenToGround: shift Y so minY → 0  (city streets at world Y=0)
                // centred mode   : shift Y to centroid  (car pivots around body centre)
                float originY  = flattenToGround ? minY : (minY + maxY) * 0.5f;

                float maxDim   = Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ));
                float invNorm  = maxDim > 1e-6f ? targetWorldSize / maxDim : targetWorldSize;

                Debug.WriteLine(
                    $"[GlbLoader] '{Path.GetFileName(path)}'  " +
                    $"Y[{minY:F2}..{maxY:F2}]  maxDim={maxDim:F2}  " +
                    $"targetSize={targetWorldSize}  groundFlat={flattenToGround}");

                // ══ PASS 2: build WPF geometry ═════════════════════════════════════
                var group = new Model3DGroup();

                foreach (var mesh in scene.Meshes)
                {
                    if (!mesh.HasVertices || !mesh.HasFaces) continue;

                    // ── vertices ───────────────────────────────────────────────────
                    var pts = new Point3DCollection(mesh.VertexCount);
                    foreach (var v in mesh.Vertices)
                        pts.Add(new WpfPoint3D(
                            (v.X - cx)      * invNorm,   // centre X
                            (v.Y - originY) * invNorm,   // ground or centre Y
                            (v.Z - cz)      * invNorm)); // centre Z

                    // ── normals ────────────────────────────────────────────────────
                    var norms = new Vector3DCollection(mesh.VertexCount);
                    if (mesh.HasNormals)
                        foreach (var n in mesh.Normals)
                            norms.Add(new WpfVector3D(n.X, n.Y, n.Z));

                    // ── triangle indices (guaranteed by Triangulate) ────────────────
                    var idxs    = new Int32Collection(mesh.FaceCount * 3);
                    int skipped = 0;
                    foreach (var face in mesh.Faces)
                    {
                        if (face.IndexCount != 3) { skipped++; continue; }
                        idxs.Add(face.Indices[0]);
                        idxs.Add(face.Indices[1]);
                        idxs.Add(face.Indices[2]);
                    }
                    if (skipped > 0)
                        Debug.WriteLine($"[GlbLoader] '{mesh.Name}': {skipped} non-tri faces skipped");

                    var wpfMesh = new MeshGeometry3D
                    {
                        Positions       = pts,
                        TriangleIndices = idxs,
                        Normals         = norms.Count == pts.Count ? norms : new()
                    };

                    // ── material ───────────────────────────────────────────────────
                    // Assimp maps GLTF PBR baseColorFactor → ColorDiffuse
                    var mat = BuildMaterial(scene, mesh.MaterialIndex);

                    group.Children.Add(new GeometryModel3D(wpfMesh, mat)
                    {
                        // Double-sided rendering: eliminates winding-order artefacts.
                        BackMaterial = mat
                    });
                }

                Debug.WriteLine($"[GlbLoader] ✓ {group.Children.Count} mesh(es)");
                return group;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GlbLoader] ✗ {Path.GetFileName(path)}: {ex.Message}");
                return null;
            }
        }

        // ── Material helper ────────────────────────────────────────────────────────
        private static MaterialGroup BuildMaterial(Scene scene, int idx)
        {
            Brush diff = new SolidColorBrush(Color.FromRgb(180, 182, 192));

            if (idx >= 0 && idx < scene.MaterialCount)
            {
                var m = scene.Materials[idx];
                if (m.HasColorDiffuse)
                {
                    var c = m.ColorDiffuse;
                    diff = new SolidColorBrush(Color.FromScRgb(
                        Sat(c.A), Sat(c.R), Sat(c.G), Sat(c.B)));
                }
            }

            var mg = new MaterialGroup();
            mg.Children.Add(new DiffuseMaterial(diff));
            mg.Children.Add(new SpecularMaterial(
                new SolidColorBrush(Color.FromRgb(228, 232, 244)), 36));
            return mg;
        }

        private static float Sat(float v) => Math.Max(0f, Math.Min(1f, v));
    }
}

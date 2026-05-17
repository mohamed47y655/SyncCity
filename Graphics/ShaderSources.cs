namespace SyncCity.Graphics
{
    /// <summary>
    /// All GLSL sources embedded as C# string literals.
    /// Embedding avoids file I/O, encoding issues, and CRLF GPU driver bugs.
    ///
    /// ── Radar Shader ──
    /// Purpose    : cyberpunk "Thread Monitor" overlay rendered in the GLWpfControl.
    /// Coordinate : 2D NDC (Normalised Device Coordinates), range [-1, 1].
    /// Vertex layout:
    ///   location 0 = position (vec2)   — 2 floats
    ///   location 1 = colour   (vec4)   — 4 floats
    ///   stride = 6 × sizeof(float) = 24 bytes
    ///
    /// Two draw modes (uIsPoint uniform):
    ///   0 = GL_LINES  → straight segments (grid rings, edges, sweep line)
    ///   1 = GL_POINTS → circular glow sprites (car/building nodes)
    /// </summary>
    internal static class ShaderSources
    {
        public const string RadarVert = @"#version 330 core
layout(location = 0) in vec2 aPosition;
layout(location = 1) in vec4 aColor;
uniform float uPointSize;
out vec4 vColor;
void main()
{
    vColor      = aColor;
    gl_Position = vec4(aPosition, 0.0, 1.0);
    gl_PointSize = uPointSize;
}";

        /// <summary>
        /// Fragment shader with two modes:
        ///   uIsPoint == 0 → opaque solid line colour
        ///   uIsPoint == 1 → circular point sprite with bright core + soft outer glow
        ///     Uses gl_PointCoord (range [0,1]² per point) to craft a radial gradient.
        ///     Pixels outside unit circle are discarded (transparent corners).
        /// </summary>
        public const string RadarFrag = @"#version 330 core
in vec4 vColor;
uniform int uIsPoint;
out vec4 FragColor;
void main()
{
    if (uIsPoint == 1)
    {
        vec2  uv   = gl_PointCoord * 2.0 - 1.0;   // remap [0,1] -> [-1,1]
        float dist = length(uv);
        if (dist > 1.0) discard;                   // clip to circle

        float core  = 1.0 - smoothstep(0.00, 0.35, dist);  // bright centre
        float glow  = 1.0 - smoothstep(0.35, 1.00, dist);  // soft halo
        float alpha = core * 0.95 + glow * 0.45;
        FragColor   = vec4(vColor.rgb + core * 0.5, vColor.a * alpha);
    }
    else
    {
        FragColor = vColor;
    }
}";
    }
}

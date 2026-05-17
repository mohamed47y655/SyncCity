using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace SyncCity.Graphics
{
    /// <summary>
    /// Wraps an OpenGL GLSL shader program (one vertex + one fragment shader).
    /// All methods must be called on the GL context thread.
    /// </summary>
    public sealed class ShaderProgram : IDisposable
    {
        public int Handle { get; private set; }

        public ShaderProgram(string vertSrc, string fragSrc)
        {
            int vert = Compile(ShaderType.VertexShader,   Normalise(vertSrc));
            int frag = Compile(ShaderType.FragmentShader, Normalise(fragSrc));

            Handle = GL.CreateProgram();
            GL.AttachShader(Handle, vert);
            GL.AttachShader(Handle, frag);
            GL.LinkProgram(Handle);
            GL.GetProgram(Handle, GetProgramParameterName.LinkStatus, out int linked);
            if (linked == 0)
                throw new Exception($"[ShaderProgram] Link error:\n{GL.GetProgramInfoLog(Handle)}");

            GL.DetachShader(Handle, vert); GL.DeleteShader(vert);
            GL.DetachShader(Handle, frag); GL.DeleteShader(frag);
        }

        private static int Compile(ShaderType type, string src)
        {
            int s = GL.CreateShader(type);
            GL.ShaderSource(s, src);
            GL.CompileShader(s);
            GL.GetShader(s, ShaderParameter.CompileStatus, out int ok);
            if (ok == 0)
                throw new Exception($"[ShaderProgram] {type} error:\n{GL.GetShaderInfoLog(s)}");
            return s;
        }

        // Normalise line-endings to LF — prevents driver CRLF parsing bugs
        private static string Normalise(string src) => src.Replace("\r\n", "\n").Replace('\r', '\n');

        public void Use() => GL.UseProgram(Handle);
        public static void Unbind() => GL.UseProgram(0);

        private int GetLoc(string name)
        {
            int loc = GL.GetUniformLocation(Handle, name);
            // -1 = uniform not found (might be optimised away by GLSL) — not an error
            return loc;
        }

        public void SetInt    (string n, int     v) => GL.Uniform1(GetLoc(n), v);
        public void SetFloat  (string n, float   v) => GL.Uniform1(GetLoc(n), v);
        public void SetVector2(string n, Vector2 v) => GL.Uniform2(GetLoc(n), v);
        public void SetVector3(string n, Vector3 v) => GL.Uniform3(GetLoc(n), v);
        public void SetMatrix4(string n, Matrix4 v, bool transpose = false)
            => GL.UniformMatrix4(GetLoc(n), transpose, ref v);
        public void SetMatrix3(string n, Matrix3 v)
            => GL.UniformMatrix3(GetLoc(n), false, ref v);

        private bool _disposed;
        public void Dispose()
        {
            if (!_disposed) { GL.DeleteProgram(Handle); _disposed = true; }
        }
    }
}

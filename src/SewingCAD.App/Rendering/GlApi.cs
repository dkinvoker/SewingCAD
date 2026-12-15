namespace SewingCAD.App.Rendering;

/// <summary>The OpenGL (3.3 core / ES 3.0) functions used by the 3D preview, loaded through the host's GetProcAddress.</summary>
public sealed unsafe class GlApi
{
    public const int GL_DEPTH_BUFFER_BIT = 0x100, GL_COLOR_BUFFER_BIT = 0x4000;
    public const int GL_TRIANGLES = 4;
    public const int GL_DEPTH_TEST = 0x0B71, GL_CULL_FACE = 0x0B44, GL_BLEND = 0x0BE2, GL_POLYGON_OFFSET_FILL = 0x8037, GL_SCISSOR_TEST = 0x0C11;
    public const int GL_LEQUAL = 0x0203, GL_LESS = 0x0201, GL_BACK = 0x0405;
    public const int GL_ARRAY_BUFFER = 0x8892, GL_ELEMENT_ARRAY_BUFFER = 0x8893, GL_STATIC_DRAW = 0x88E4, GL_DYNAMIC_DRAW = 0x88E8;
    public const int GL_FLOAT = 0x1406, GL_UNSIGNED_INT = 0x1405, GL_UNSIGNED_BYTE = 0x1401;
    public const int GL_VERTEX_SHADER = 0x8B31, GL_FRAGMENT_SHADER = 0x8B30, GL_COMPILE_STATUS = 0x8B81, GL_LINK_STATUS = 0x8B82, GL_INFO_LOG_LENGTH = 0x8B84;
    public const int GL_TEXTURE_2D = 0x0DE1, GL_TEXTURE0 = 0x84C0, GL_RGBA = 0x1908, GL_RGBA8 = 0x8058;
    public const int GL_TEXTURE_MIN_FILTER = 0x2801, GL_TEXTURE_MAG_FILTER = 0x2800, GL_TEXTURE_WRAP_S = 0x2802, GL_TEXTURE_WRAP_T = 0x2803;
    public const int GL_LINEAR = 0x2601, GL_LINEAR_MIPMAP_LINEAR = 0x2703, GL_REPEAT = 0x2901, GL_CLAMP_TO_EDGE = 0x812F, GL_NEAREST = 0x2600;
    public const int GL_TEXTURE_MAX_LEVEL = 0x813D, GL_TEXTURE_MAX_ANISOTROPY = 0x84FE;
    public const int GL_DEPTH_COMPONENT = 0x1902, GL_DEPTH_COMPONENT24 = 0x81A6, GL_TEXTURE_COMPARE_MODE = 0x884C, GL_COMPARE_REF_TO_TEXTURE = 0x884E, GL_TEXTURE_COMPARE_FUNC = 0x884D;
    public const int GL_FRAMEBUFFER = 0x8D40, GL_READ_FRAMEBUFFER = 0x8CA8, GL_DRAW_FRAMEBUFFER = 0x8CA9, GL_RENDERBUFFER = 0x8D41;
    public const int GL_COLOR_ATTACHMENT0 = 0x8CE0, GL_DEPTH_ATTACHMENT = 0x8D00, GL_FRAMEBUFFER_COMPLETE = 0x8CD5, GL_DEPTH24_STENCIL8 = 0x88F0, GL_DEPTH_STENCIL_ATTACHMENT = 0x821A;
    public const int GL_MAX_SAMPLES = 0x8D57, GL_FRAMEBUFFER_BINDING = 0x8CA6, GL_NONE = 0;
    public const int GL_PACK_ALIGNMENT = 0x0D05, GL_UNPACK_ALIGNMENT = 0x0CF5;

    public delegate* unmanaged<int, int, int, int, void> Viewport;
    public delegate* unmanaged<float, float, float, float, void> ClearColor;
    public delegate* unmanaged<int, void> Clear;
    public delegate* unmanaged<int, void> Enable;
    public delegate* unmanaged<int, void> Disable;
    public delegate* unmanaged<int, void> DepthFunc;
    public delegate* unmanaged<byte, void> DepthMask;
    public delegate* unmanaged<int, void> CullFace;
    public delegate* unmanaged<float, float, void> PolygonOffset;
    public delegate* unmanaged<int, int*, void> GenBuffers;
    public delegate* unmanaged<int, int*, void> DeleteBuffers;
    public delegate* unmanaged<int, int, void> BindBuffer;
    public delegate* unmanaged<int, nint, void*, int, void> BufferData;
    public delegate* unmanaged<int, int*, void> GenVertexArrays;
    public delegate* unmanaged<int, int*, void> DeleteVertexArrays;
    public delegate* unmanaged<int, void> BindVertexArray;
    public delegate* unmanaged<int, void> EnableVertexAttribArray;
    public delegate* unmanaged<int, void> DisableVertexAttribArray;
    public delegate* unmanaged<int, int, int, byte, int, nint, void> VertexAttribPointer;
    public delegate* unmanaged<int, float, float, float, float, void> VertexAttrib4f;
    public delegate* unmanaged<int, int> CreateShader;
    public delegate* unmanaged<int, int, byte**, int*, void> ShaderSource;
    public delegate* unmanaged<int, void> CompileShader;
    public delegate* unmanaged<int, int, int*, void> GetShaderiv;
    public delegate* unmanaged<int, int, int*, byte*, void> GetShaderInfoLog;
    public delegate* unmanaged<int, void> DeleteShader;
    public delegate* unmanaged<int> CreateProgram;
    public delegate* unmanaged<int, int, void> AttachShader;
    public delegate* unmanaged<int, int, byte*, void> BindAttribLocation;
    public delegate* unmanaged<int, void> LinkProgram;
    public delegate* unmanaged<int, int, int*, void> GetProgramiv;
    public delegate* unmanaged<int, int, int*, byte*, void> GetProgramInfoLog;
    public delegate* unmanaged<int, void> UseProgram;
    public delegate* unmanaged<int, void> DeleteProgram;
    public delegate* unmanaged<int, byte*, int> GetUniformLocation;
    public delegate* unmanaged<int, int, void> Uniform1i;
    public delegate* unmanaged<int, float, void> Uniform1f;
    public delegate* unmanaged<int, float, float, void> Uniform2f;
    public delegate* unmanaged<int, float, float, float, void> Uniform3f;
    public delegate* unmanaged<int, float, float, float, float, void> Uniform4f;
    public delegate* unmanaged<int, int, byte, float*, void> UniformMatrix4fv;
    public delegate* unmanaged<int, int*, void> GenTextures;
    public delegate* unmanaged<int, int*, void> DeleteTextures;
    public delegate* unmanaged<int, int, void> BindTexture;
    public delegate* unmanaged<int, void> ActiveTexture;
    public delegate* unmanaged<int, int, int, int, int, int, int, int, void*, void> TexImage2D;
    public delegate* unmanaged<int, int, int, void> TexParameteri;
    public delegate* unmanaged<int, int, float, void> TexParameterf;
    public delegate* unmanaged<int, int, void> PixelStorei;
    public delegate* unmanaged<int, int*, void> GenFramebuffers;
    public delegate* unmanaged<int, int*, void> DeleteFramebuffers;
    public delegate* unmanaged<int, int, void> BindFramebuffer;
    public delegate* unmanaged<int, int, int, int, int, void> FramebufferTexture2D;
    public delegate* unmanaged<int, int, int, int, void> FramebufferRenderbuffer;
    public delegate* unmanaged<int, int> CheckFramebufferStatus;
    public delegate* unmanaged<int, int*, void> GenRenderbuffers;
    public delegate* unmanaged<int, int*, void> DeleteRenderbuffers;
    public delegate* unmanaged<int, int, void> BindRenderbuffer;
    public delegate* unmanaged<int, int, int, int, int, void> RenderbufferStorageMultisample;
    public delegate* unmanaged<int, int, int, int, int, int, int, int, int, int, void> BlitFramebuffer;
    public delegate* unmanaged<int, int, int, nint, void> DrawElements;
    public delegate* unmanaged<int, int, int, void> DrawArrays;
    public delegate* unmanaged<int, int*, void> GetIntegerv;
    public delegate* unmanaged<int> GetError;
    public delegate* unmanaged<int, int, int, int, int, int, void*, void> ReadPixels;
    public delegate* unmanaged<int, int*, void> DrawBuffers;
    public delegate* unmanaged<int, void> ReadBuffer;

    public GlApi(Func<string, nint> load)
    {
        nint L(string name)
        {
            var p = load(name);
            if (p == 0) p = load(name + "OES");
            if (p == 0) p = load(name + "EXT");
            if (p == 0) throw new InvalidOperationException($"OpenGL function {name} is not available.");
            return p;
        }
        Viewport = (delegate* unmanaged<int, int, int, int, void>)L("glViewport");
        ClearColor = (delegate* unmanaged<float, float, float, float, void>)L("glClearColor");
        Clear = (delegate* unmanaged<int, void>)L("glClear");
        Enable = (delegate* unmanaged<int, void>)L("glEnable");
        Disable = (delegate* unmanaged<int, void>)L("glDisable");
        DepthFunc = (delegate* unmanaged<int, void>)L("glDepthFunc");
        DepthMask = (delegate* unmanaged<byte, void>)L("glDepthMask");
        CullFace = (delegate* unmanaged<int, void>)L("glCullFace");
        PolygonOffset = (delegate* unmanaged<float, float, void>)L("glPolygonOffset");
        GenBuffers = (delegate* unmanaged<int, int*, void>)L("glGenBuffers");
        DeleteBuffers = (delegate* unmanaged<int, int*, void>)L("glDeleteBuffers");
        BindBuffer = (delegate* unmanaged<int, int, void>)L("glBindBuffer");
        BufferData = (delegate* unmanaged<int, nint, void*, int, void>)L("glBufferData");
        GenVertexArrays = (delegate* unmanaged<int, int*, void>)L("glGenVertexArrays");
        DeleteVertexArrays = (delegate* unmanaged<int, int*, void>)L("glDeleteVertexArrays");
        BindVertexArray = (delegate* unmanaged<int, void>)L("glBindVertexArray");
        EnableVertexAttribArray = (delegate* unmanaged<int, void>)L("glEnableVertexAttribArray");
        DisableVertexAttribArray = (delegate* unmanaged<int, void>)L("glDisableVertexAttribArray");
        VertexAttribPointer = (delegate* unmanaged<int, int, int, byte, int, nint, void>)L("glVertexAttribPointer");
        VertexAttrib4f = (delegate* unmanaged<int, float, float, float, float, void>)L("glVertexAttrib4f");
        CreateShader = (delegate* unmanaged<int, int>)L("glCreateShader");
        ShaderSource = (delegate* unmanaged<int, int, byte**, int*, void>)L("glShaderSource");
        CompileShader = (delegate* unmanaged<int, void>)L("glCompileShader");
        GetShaderiv = (delegate* unmanaged<int, int, int*, void>)L("glGetShaderiv");
        GetShaderInfoLog = (delegate* unmanaged<int, int, int*, byte*, void>)L("glGetShaderInfoLog");
        DeleteShader = (delegate* unmanaged<int, void>)L("glDeleteShader");
        CreateProgram = (delegate* unmanaged<int>)L("glCreateProgram");
        AttachShader = (delegate* unmanaged<int, int, void>)L("glAttachShader");
        BindAttribLocation = (delegate* unmanaged<int, int, byte*, void>)L("glBindAttribLocation");
        LinkProgram = (delegate* unmanaged<int, void>)L("glLinkProgram");
        GetProgramiv = (delegate* unmanaged<int, int, int*, void>)L("glGetProgramiv");
        GetProgramInfoLog = (delegate* unmanaged<int, int, int*, byte*, void>)L("glGetProgramInfoLog");
        UseProgram = (delegate* unmanaged<int, void>)L("glUseProgram");
        DeleteProgram = (delegate* unmanaged<int, void>)L("glDeleteProgram");
        GetUniformLocation = (delegate* unmanaged<int, byte*, int>)L("glGetUniformLocation");
        Uniform1i = (delegate* unmanaged<int, int, void>)L("glUniform1i");
        Uniform1f = (delegate* unmanaged<int, float, void>)L("glUniform1f");
        Uniform2f = (delegate* unmanaged<int, float, float, void>)L("glUniform2f");
        Uniform3f = (delegate* unmanaged<int, float, float, float, void>)L("glUniform3f");
        Uniform4f = (delegate* unmanaged<int, float, float, float, float, void>)L("glUniform4f");
        UniformMatrix4fv = (delegate* unmanaged<int, int, byte, float*, void>)L("glUniformMatrix4fv");
        GenTextures = (delegate* unmanaged<int, int*, void>)L("glGenTextures");
        DeleteTextures = (delegate* unmanaged<int, int*, void>)L("glDeleteTextures");
        BindTexture = (delegate* unmanaged<int, int, void>)L("glBindTexture");
        ActiveTexture = (delegate* unmanaged<int, void>)L("glActiveTexture");
        TexImage2D = (delegate* unmanaged<int, int, int, int, int, int, int, int, void*, void>)L("glTexImage2D");
        TexParameteri = (delegate* unmanaged<int, int, int, void>)L("glTexParameteri");
        TexParameterf = (delegate* unmanaged<int, int, float, void>)L("glTexParameterf");
        PixelStorei = (delegate* unmanaged<int, int, void>)L("glPixelStorei");
        GenFramebuffers = (delegate* unmanaged<int, int*, void>)L("glGenFramebuffers");
        DeleteFramebuffers = (delegate* unmanaged<int, int*, void>)L("glDeleteFramebuffers");
        BindFramebuffer = (delegate* unmanaged<int, int, void>)L("glBindFramebuffer");
        FramebufferTexture2D = (delegate* unmanaged<int, int, int, int, int, void>)L("glFramebufferTexture2D");
        FramebufferRenderbuffer = (delegate* unmanaged<int, int, int, int, void>)L("glFramebufferRenderbuffer");
        CheckFramebufferStatus = (delegate* unmanaged<int, int>)L("glCheckFramebufferStatus");
        GenRenderbuffers = (delegate* unmanaged<int, int*, void>)L("glGenRenderbuffers");
        DeleteRenderbuffers = (delegate* unmanaged<int, int*, void>)L("glDeleteRenderbuffers");
        BindRenderbuffer = (delegate* unmanaged<int, int, void>)L("glBindRenderbuffer");
        RenderbufferStorageMultisample = (delegate* unmanaged<int, int, int, int, int, void>)L("glRenderbufferStorageMultisample");
        BlitFramebuffer = (delegate* unmanaged<int, int, int, int, int, int, int, int, int, int, void>)L("glBlitFramebuffer");
        DrawElements = (delegate* unmanaged<int, int, int, nint, void>)L("glDrawElements");
        DrawArrays = (delegate* unmanaged<int, int, int, void>)L("glDrawArrays");
        GetIntegerv = (delegate* unmanaged<int, int*, void>)L("glGetIntegerv");
        GetError = (delegate* unmanaged<int>)L("glGetError");
        ReadPixels = (delegate* unmanaged<int, int, int, int, int, int, void*, void>)L("glReadPixels");
        DrawBuffers = (delegate* unmanaged<int, int*, void>)L("glDrawBuffers");
        ReadBuffer = (delegate* unmanaged<int, void>)L("glReadBuffer");
    }

    public int GenBuffer() { int id; GenBuffers(1, &id); return id; }
    public int GenTexture() { int id; GenTextures(1, &id); return id; }
    public int GenVertexArray() { int id; GenVertexArrays(1, &id); return id; }
    public int GenFramebuffer() { int id; GenFramebuffers(1, &id); return id; }
    public int GenRenderbuffer() { int id; GenRenderbuffers(1, &id); return id; }
    public void DeleteBuffer(int id) { if (id != 0) DeleteBuffers(1, &id); }
    public void DeleteTexture(int id) { if (id != 0) DeleteTextures(1, &id); }
    public void DeleteVertexArray(int id) { if (id != 0) DeleteVertexArrays(1, &id); }
    public void DeleteFramebuffer(int id) { if (id != 0) DeleteFramebuffers(1, &id); }
    public void DeleteRenderbuffer(int id) { if (id != 0) DeleteRenderbuffers(1, &id); }

    public int GetInteger(int pname) { int v; GetIntegerv(pname, &v); return v; }

    public int Uniform(int program, string name)
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(name + "\0");
        fixed (byte* p = bytes) return GetUniformLocation(program, p);
    }

    public void Upload<T>(int target, T[] data, int usage) where T : unmanaged
    {
        fixed (T* p = data) BufferData(target, (nint)(data.Length * sizeof(T)), p, usage);
    }

    public int CompileProgram(string vertex, string fragment, params string[] attributes)
    {
        var vs = Compile(GL_VERTEX_SHADER, vertex);
        var fs = Compile(GL_FRAGMENT_SHADER, fragment);
        var prog = CreateProgram();
        AttachShader(prog, vs);
        AttachShader(prog, fs);
        for (var i = 0; i < attributes.Length; i++)
        {
            var bytes = System.Text.Encoding.ASCII.GetBytes(attributes[i] + "\0");
            fixed (byte* p = bytes) BindAttribLocation(prog, i, p);
        }
        LinkProgram(prog);
        int ok;
        GetProgramiv(prog, GL_LINK_STATUS, &ok);
        DeleteShader(vs);
        DeleteShader(fs);
        if (ok == 0) throw new InvalidOperationException("Shader link failed: " + ProgramLog(prog));
        return prog;
    }

    private int Compile(int type, string source)
    {
        var s = CreateShader(type);
        var bytes = System.Text.Encoding.UTF8.GetBytes(source);
        fixed (byte* p = bytes)
        {
            var ptr = p;
            var len = bytes.Length;
            ShaderSource(s, 1, &ptr, &len);
        }
        CompileShader(s);
        int ok;
        GetShaderiv(s, GL_COMPILE_STATUS, &ok);
        if (ok == 0)
        {
            int n;
            GetShaderiv(s, GL_INFO_LOG_LENGTH, &n);
            var buf = new byte[Math.Max(1, n)];
            fixed (byte* b = buf) GetShaderInfoLog(s, buf.Length, &n, b);
            throw new InvalidOperationException("Shader compile failed: " + System.Text.Encoding.UTF8.GetString(buf, 0, Math.Max(0, n)));
        }
        return s;
    }

    private string ProgramLog(int prog)
    {
        int n;
        GetProgramiv(prog, GL_INFO_LOG_LENGTH, &n);
        var buf = new byte[Math.Max(1, n)];
        fixed (byte* b = buf) GetProgramInfoLog(prog, buf.Length, &n, b);
        return System.Text.Encoding.UTF8.GetString(buf, 0, Math.Max(0, n));
    }

}

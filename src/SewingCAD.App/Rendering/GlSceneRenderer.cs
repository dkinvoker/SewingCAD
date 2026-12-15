using System.Numerics;
using SewingCAD.Core.Rendering;

namespace SewingCAD.App.Rendering;

/// <summary>
/// GPU renderer of a <see cref="Scene"/>: the same physically based fabric shading as <see cref="SoftwareRenderer"/>
/// (weave maps, decals, wrapped diffuse, GGX and sheen, ACES tone mapping) with a hardware PCF shadow map, baked
/// ambient occlusion and 4x MSAA. Works on OpenGL 3.3 core and OpenGL ES 3.0 (ANGLE on Windows).
/// </summary>
public sealed unsafe class GlSceneRenderer : IDisposable
{
    private readonly GlApi _gl;
    private readonly bool _es;
    private int _prog, _shadowProg, _bgProg;
    private int _emptyVao;
    private int _shadowFbo, _shadowTex;
    private const int ShadowSize = 2048;
    private int _msFbo, _msColor, _msDepth, _msW, _msH, _samples;
    private readonly Dictionary<Texture2D, int> _textures = [];
    private readonly List<GpuMesh> _meshes = [];
    private Scene? _scene;
    private readonly Dictionary<string, int> _u = [];

    private sealed class GpuMesh
    {
        public int Vao, Vbo, Ibo, Count;
        public required SceneObject Object { get; init; }
    }

    public GlSceneRenderer(GlApi gl, bool es)
    {
        _gl = gl;
        _es = es;
        var header = es ? "#version 300 es\nprecision highp float;\nprecision highp sampler2DShadow;\n" : "#version 330 core\n";
        _prog = gl.CompileProgram(header + MainVs, header + MainFs, "aPos", "aNormal", "aUv", "aTangent", "aAo");
        _shadowProg = gl.CompileProgram(header + ShadowVs, header + ShadowFs, "aPos");
        _bgProg = gl.CompileProgram(header + BgVs, header + BgFs);
        _emptyVao = gl.GenVertexArray();

        _shadowTex = gl.GenTexture();
        gl.BindTexture(GlApi.GL_TEXTURE_2D, _shadowTex);
        gl.TexImage2D(GlApi.GL_TEXTURE_2D, 0, GlApi.GL_DEPTH_COMPONENT24, ShadowSize, ShadowSize, 0, GlApi.GL_DEPTH_COMPONENT, GlApi.GL_UNSIGNED_INT, null);
        gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_MIN_FILTER, GlApi.GL_LINEAR);
        gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_MAG_FILTER, GlApi.GL_LINEAR);
        gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_WRAP_S, GlApi.GL_CLAMP_TO_EDGE);
        gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_WRAP_T, GlApi.GL_CLAMP_TO_EDGE);
        gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_COMPARE_MODE, GlApi.GL_COMPARE_REF_TO_TEXTURE);
        gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_COMPARE_FUNC, GlApi.GL_LEQUAL);
        _shadowFbo = gl.GenFramebuffer();
        gl.BindFramebuffer(GlApi.GL_FRAMEBUFFER, _shadowFbo);
        gl.FramebufferTexture2D(GlApi.GL_FRAMEBUFFER, GlApi.GL_DEPTH_ATTACHMENT, GlApi.GL_TEXTURE_2D, _shadowTex, 0);
        var none = GlApi.GL_NONE;
        gl.DrawBuffers(1, &none);
        gl.ReadBuffer(GlApi.GL_NONE);
        if (gl.CheckFramebufferStatus(GlApi.GL_FRAMEBUFFER) != GlApi.GL_FRAMEBUFFER_COMPLETE)
            throw new InvalidOperationException("Shadow framebuffer is incomplete.");
        _samples = Math.Clamp(gl.GetInteger(GlApi.GL_MAX_SAMPLES), 1, 4);
        while (gl.GetError() != 0) { }
    }

    /// <summary>Replaces the scene (uploads meshes; textures are shared between scenes).</summary>
    public void SetScene(Scene? scene)
    {
        if (ReferenceEquals(scene, _scene)) return;
        foreach (var m in _meshes)
        {
            _gl.DeleteVertexArray(m.Vao);
            _gl.DeleteBuffer(m.Vbo);
            _gl.DeleteBuffer(m.Ibo);
        }
        _meshes.Clear();
        _scene = scene;
        if (scene == null) return;
        foreach (var o in scene.Objects) _meshes.Add(Upload(o));
        // textures no longer referenced are released
        var used = new HashSet<Texture2D>();
        foreach (var o in scene.Objects)
            foreach (var t in Textures(o.Material)) used.Add(t);
        foreach (var t in _textures.Keys.Where(t => !used.Contains(t)).ToList())
        {
            _gl.DeleteTexture(_textures[t]);
            _textures.Remove(t);
        }
    }

    private static IEnumerable<Texture2D> Textures(SceneMaterial m)
    {
        if (m.Pattern != null) yield return m.Pattern;
        if (m.Fabric != null) { yield return m.Fabric.Detail; yield return m.Fabric.Normal; }
        if (m.Overlay != null) yield return m.Overlay;
        if (m.OverlayHeight != null) yield return m.OverlayHeight;
    }

    private GpuMesh Upload(SceneObject o)
    {
        var m = o.Mesh;
        const int stride = 3 + 3 + 2 + 4 + 1;
        var n = m.Positions.Length;
        var data = new float[n * stride];
        var hasUv = m.Uvs.Length == n;
        for (var i = 0; i < n; i++)
        {
            var k = i * stride;
            var p = m.Positions[i];
            var nn = m.Normals.Length == n ? m.Normals[i] : Vector3.UnitY;
            data[k] = p.X; data[k + 1] = p.Y; data[k + 2] = p.Z;
            data[k + 3] = nn.X; data[k + 4] = nn.Y; data[k + 5] = nn.Z;
            if (hasUv) { data[k + 6] = m.Uvs[i].X; data[k + 7] = m.Uvs[i].Y; }
            var t = o.Tangents != null && o.Tangents.Length == n ? o.Tangents[i] : new Vector4(1, 0, 0, 1);
            data[k + 8] = t.X; data[k + 9] = t.Y; data[k + 10] = t.Z; data[k + 11] = t.W;
            data[k + 12] = o.Ao != null && o.Ao.Length == n ? o.Ao[i] : 1;
        }
        var g = new GpuMesh { Object = o, Vao = _gl.GenVertexArray(), Vbo = _gl.GenBuffer(), Ibo = _gl.GenBuffer(), Count = m.Indices.Length };
        _gl.BindVertexArray(g.Vao);
        _gl.BindBuffer(GlApi.GL_ARRAY_BUFFER, g.Vbo);
        _gl.Upload(GlApi.GL_ARRAY_BUFFER, data, GlApi.GL_STATIC_DRAW);
        _gl.BindBuffer(GlApi.GL_ELEMENT_ARRAY_BUFFER, g.Ibo);
        _gl.Upload(GlApi.GL_ELEMENT_ARRAY_BUFFER, m.Indices, GlApi.GL_STATIC_DRAW);
        var sizes = new[] { 3, 3, 2, 4, 1 };
        var off = 0;
        for (var a = 0; a < sizes.Length; a++)
        {
            _gl.EnableVertexAttribArray(a);
            _gl.VertexAttribPointer(a, sizes[a], GlApi.GL_FLOAT, 0, stride * 4, off * 4);
            off += sizes[a];
        }
        _gl.BindVertexArray(0);
        return g;
    }

    private int Texture(Texture2D t)
    {
        if (_textures.TryGetValue(t, out var id)) return id;
        id = _gl.GenTexture();
        _gl.BindTexture(GlApi.GL_TEXTURE_2D, id);
        _gl.PixelStorei(GlApi.GL_UNPACK_ALIGNMENT, 1);
        for (var l = 0; l < t.Levels.Count; l++)
        {
            var (w, h, d) = t.Levels[l];
            fixed (byte* p = d) _gl.TexImage2D(GlApi.GL_TEXTURE_2D, l, GlApi.GL_RGBA8, w, h, 0, GlApi.GL_RGBA, GlApi.GL_UNSIGNED_BYTE, p);
        }
        _gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_MAX_LEVEL, t.Levels.Count - 1);
        _gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_MIN_FILTER, GlApi.GL_LINEAR_MIPMAP_LINEAR);
        _gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_MAG_FILTER, GlApi.GL_LINEAR);
        var wrap = t.Wrap ? GlApi.GL_REPEAT : GlApi.GL_CLAMP_TO_EDGE;
        _gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_WRAP_S, wrap);
        _gl.TexParameteri(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_WRAP_T, wrap);
        _gl.TexParameterf(GlApi.GL_TEXTURE_2D, GlApi.GL_TEXTURE_MAX_ANISOTROPY, 8);
        while (_gl.GetError() != 0) { } // anisotropic filtering is optional
        _textures[t] = id;
        return id;
    }

    private void EnsureTarget(int w, int h)
    {
        if (_msFbo != 0 && w == _msW && h == _msH) return;
        _gl.DeleteFramebuffer(_msFbo);
        _gl.DeleteRenderbuffer(_msColor);
        _gl.DeleteRenderbuffer(_msDepth);
        _msW = w;
        _msH = h;
        _msFbo = _gl.GenFramebuffer();
        _gl.BindFramebuffer(GlApi.GL_FRAMEBUFFER, _msFbo);
        _msColor = _gl.GenRenderbuffer();
        _gl.BindRenderbuffer(GlApi.GL_RENDERBUFFER, _msColor);
        _gl.RenderbufferStorageMultisample(GlApi.GL_RENDERBUFFER, _samples, GlApi.GL_RGBA8, w, h);
        _gl.FramebufferRenderbuffer(GlApi.GL_FRAMEBUFFER, GlApi.GL_COLOR_ATTACHMENT0, GlApi.GL_RENDERBUFFER, _msColor);
        _msDepth = _gl.GenRenderbuffer();
        _gl.BindRenderbuffer(GlApi.GL_RENDERBUFFER, _msDepth);
        _gl.RenderbufferStorageMultisample(GlApi.GL_RENDERBUFFER, _samples, GlApi.GL_DEPTH24_STENCIL8, w, h);
        _gl.FramebufferRenderbuffer(GlApi.GL_FRAMEBUFFER, GlApi.GL_DEPTH_STENCIL_ATTACHMENT, GlApi.GL_RENDERBUFFER, _msDepth);
        if (_gl.CheckFramebufferStatus(GlApi.GL_FRAMEBUFFER) != GlApi.GL_FRAMEBUFFER_COMPLETE)
            throw new InvalidOperationException("Multisampled framebuffer is incomplete.");
    }

    private int U(int prog, string name)
    {
        var key = prog + ":" + name;
        if (!_u.TryGetValue(key, out var loc)) _u[key] = loc = _gl.Uniform(prog, name);
        return loc;
    }

    private void Mat(int prog, string name, Matrix4x4 m) => _gl.UniformMatrix4fv(U(prog, name), 1, 0, (float*)&m);
    private void Vec3(int prog, string name, Vector3 v) => _gl.Uniform3f(U(prog, name), v.X, v.Y, v.Z);

    /// <summary>Renders into framebuffer <paramref name="targetFb"/> of the given pixel size.</summary>
    public void Render(int targetFb, int width, int height, OrbitCamera cam)
    {
        var gl = _gl;
        var scene = _scene;
        EnsureTarget(width, height);
        var view = cam.View;
        var proj = cam.Projection(width / (float)Math.Max(1, height));
        Matrix4x4.Invert(view, out var invView);
        var lights = scene?.Lights ?? new StudioLights();
        var key = Vector3.Normalize(Vector3.TransformNormal(lights.KeyDir, invView));
        var fill = Vector3.Normalize(Vector3.TransformNormal(lights.FillDir, invView));
        var rim = Vector3.Normalize(Vector3.TransformNormal(lights.RimDir, invView));

        // ---- shadow map from the key light
        var lightVp = Matrix4x4.Identity;
        if (scene != null)
        {
            var (min, max) = scene.Bounds();
            if (min.X <= max.X)
            {
                var center = (min + max) / 2;
                var radius = (max - min).Length() / 2 + 5;
                var lv = Matrix4x4.CreateLookAt(center + key * (radius + 50), center, Math.Abs(key.Y) > 0.95f ? Vector3.UnitZ : Vector3.UnitY);
                var lp = Matrix4x4.CreateOrthographic(radius * 2, radius * 2, 1, radius * 2 + 100);
                lightVp = lv * lp;
            }
            gl.BindFramebuffer(GlApi.GL_FRAMEBUFFER, _shadowFbo);
            gl.Viewport(0, 0, ShadowSize, ShadowSize);
            gl.Disable(GlApi.GL_SCISSOR_TEST);
            gl.DepthMask(1);
            gl.Clear(GlApi.GL_DEPTH_BUFFER_BIT);
            gl.Enable(GlApi.GL_DEPTH_TEST);
            gl.DepthFunc(GlApi.GL_LEQUAL);
            gl.Disable(GlApi.GL_CULL_FACE);
            gl.Enable(GlApi.GL_POLYGON_OFFSET_FILL);
            gl.PolygonOffset(1.5f, 3f);
            gl.UseProgram(_shadowProg);
            Mat(_shadowProg, "uViewProj", lightVp);
            foreach (var m in _meshes.Where(m => m.Object.CastShadow))
            {
                gl.BindVertexArray(m.Vao);
                gl.DrawElements(GlApi.GL_TRIANGLES, m.Count, GlApi.GL_UNSIGNED_INT, 0);
            }
            gl.Disable(GlApi.GL_POLYGON_OFFSET_FILL);
        }

        // ---- main pass into the multisampled target
        gl.BindFramebuffer(GlApi.GL_FRAMEBUFFER, _msFbo);
        gl.Viewport(0, 0, width, height);
        gl.ClearColor(0, 0, 0, 1);
        gl.DepthMask(1);
        gl.Clear(GlApi.GL_COLOR_BUFFER_BIT | GlApi.GL_DEPTH_BUFFER_BIT);
        var bgTop = scene?.BackgroundTop ?? new Vector3(0.85f);
        var bgBottom = scene?.BackgroundBottom ?? new Vector3(0.7f);

        // background with the floor's shadow (drawn as a full-screen pass that reconstructs the floor plane)
        gl.Disable(GlApi.GL_DEPTH_TEST);
        gl.UseProgram(_bgProg);
        Matrix4x4.Invert(view * proj, out var invVp);
        Mat(_bgProg, "uInvViewProj", invVp);
        Mat(_bgProg, "uLightViewProj", lightVp);
        Vec3(_bgProg, "uTop", bgTop);
        Vec3(_bgProg, "uBottom", bgBottom);
        gl.Uniform1f(U(_bgProg, "uFloorY"), scene?.FloorY ?? -1e6f);
        gl.Uniform1i(U(_bgProg, "uHasFloor"), scene?.FloorY != null ? 1 : 0);
        gl.ActiveTexture(GlApi.GL_TEXTURE0 + 5);
        gl.BindTexture(GlApi.GL_TEXTURE_2D, _shadowTex);
        gl.Uniform1i(U(_bgProg, "sShadow"), 5);
        gl.BindVertexArray(_emptyVao);
        gl.DrawArrays(GlApi.GL_TRIANGLES, 0, 3);

        gl.Enable(GlApi.GL_DEPTH_TEST);
        gl.DepthFunc(GlApi.GL_LESS);
        gl.UseProgram(_prog);
        Mat(_prog, "uViewProj", view * proj);
        Mat(_prog, "uLightViewProj", lightVp);
        Vec3(_prog, "uEye", cam.Eye);
        Vec3(_prog, "uKeyDir", key); Vec3(_prog, "uKeyColor", lights.KeyColor);
        Vec3(_prog, "uFillDir", fill); Vec3(_prog, "uFillColor", lights.FillColor);
        Vec3(_prog, "uRimDir", rim); Vec3(_prog, "uRimColor", lights.RimColor);
        Vec3(_prog, "uSky", lights.SkyColor); Vec3(_prog, "uGround", lights.GroundColor);
        gl.Uniform1i(U(_prog, "sPattern"), 0);
        gl.Uniform1i(U(_prog, "sDetail"), 1);
        gl.Uniform1i(U(_prog, "sNormal"), 2);
        gl.Uniform1i(U(_prog, "sOverlay"), 3);
        gl.Uniform1i(U(_prog, "sOverlayHeight"), 4);
        gl.Uniform1i(U(_prog, "sShadow"), 5);
        foreach (var m in _meshes)
        {
            var mat = m.Object.Material;
            Vec3(_prog, "uBase", mat.BaseColor);
            gl.Uniform1f(U(_prog, "uRough"), mat.Roughness);
            gl.Uniform1f(U(_prog, "uSheen"), mat.Sheen);
            gl.Uniform1f(U(_prog, "uF0"), mat.F0);
            gl.Uniform1f(U(_prog, "uMetal"), mat.Metallic);
            gl.Uniform1f(U(_prog, "uNormalStrength"), mat.NormalStrength);
            gl.Uniform1f(U(_prog, "uDetailStrength"), mat.DetailStrength);
            gl.Uniform1f(U(_prog, "uBackFactor"), mat.BackFactor);
            gl.Uniform1i(U(_prog, "uTwoSided"), mat.TwoSided ? 1 : 0);
            if (mat.TwoSided) gl.Disable(GlApi.GL_CULL_FACE);
            else
            {
                gl.Enable(GlApi.GL_CULL_FACE);
                gl.CullFace(GlApi.GL_BACK);
            }
            Bind(0, mat.Pattern, "uHasPattern");
            gl.Uniform1f(U(_prog, "uPatternTile"), mat.PatternTileCm);
            Bind(1, mat.Fabric?.Detail, "uHasFabric");
            Bind(2, mat.Fabric?.Normal, null);
            gl.Uniform1f(U(_prog, "uFabricTile"), (mat.Fabric?.TileCm ?? 1) * mat.FabricScale);
            var hasOverlay = mat.Overlay != null && mat.OverlayRect.Z > 0;
            Bind(3, hasOverlay ? mat.Overlay : null, "uHasOverlay");
            Bind(4, hasOverlay ? mat.OverlayHeight : null, "uHasOverlayHeight");
            var r = mat.OverlayRect;
            gl.Uniform4f(U(_prog, "uOverlayRect"), r.X, r.Y, Math.Max(1e-4f, r.Z), Math.Max(1e-4f, r.W));
            gl.Uniform2f(U(_prog, "uOverlayTexel"), 1f / (mat.OverlayHeight?.Width ?? 1), 1f / (mat.OverlayHeight?.Height ?? 1));
            gl.BindVertexArray(m.Vao);
            gl.DrawElements(GlApi.GL_TRIANGLES, m.Count, GlApi.GL_UNSIGNED_INT, 0);
        }
        gl.BindVertexArray(0);
        gl.Disable(GlApi.GL_CULL_FACE);

        // ---- resolve into the target
        gl.BindFramebuffer(GlApi.GL_READ_FRAMEBUFFER, _msFbo);
        gl.BindFramebuffer(GlApi.GL_DRAW_FRAMEBUFFER, targetFb);
        gl.BlitFramebuffer(0, 0, width, height, 0, 0, width, height, GlApi.GL_COLOR_BUFFER_BIT, GlApi.GL_NEAREST);
        gl.BindFramebuffer(GlApi.GL_FRAMEBUFFER, targetFb);
    }

    private void Bind(int unit, Texture2D? t, string? flag)
    {
        _gl.ActiveTexture(GlApi.GL_TEXTURE0 + unit);
        _gl.BindTexture(GlApi.GL_TEXTURE_2D, t != null ? Texture(t) : 0);
        if (flag != null) _gl.Uniform1i(U(_prog, flag), t != null ? 1 : 0);
    }

    /// <summary>Reads the target back (bottom-up rows, RGBA) — used by tests and "save image".</summary>
    public byte[] ReadPixels(int fb, int width, int height)
    {
        var data = new byte[width * height * 4];
        _gl.BindFramebuffer(GlApi.GL_FRAMEBUFFER, fb);
        _gl.PixelStorei(GlApi.GL_PACK_ALIGNMENT, 1);
        fixed (byte* p = data) _gl.ReadPixels(0, 0, width, height, GlApi.GL_RGBA, GlApi.GL_UNSIGNED_BYTE, p);
        return data;
    }

    public void Dispose()
    {
        SetScene(null);
        foreach (var t in _textures.Values) _gl.DeleteTexture(t);
        _textures.Clear();
        _gl.DeleteFramebuffer(_msFbo);
        _gl.DeleteRenderbuffer(_msColor);
        _gl.DeleteRenderbuffer(_msDepth);
        _gl.DeleteFramebuffer(_shadowFbo);
        _gl.DeleteTexture(_shadowTex);
        _gl.DeleteVertexArray(_emptyVao);
        _gl.DeleteProgram(_prog);
        _gl.DeleteProgram(_shadowProg);
        _gl.DeleteProgram(_bgProg);
    }

    // ================================================================== shaders

    private const string ShadowVs = """
        in vec3 aPos;
        uniform mat4 uViewProj;
        void main() { gl_Position = uViewProj * vec4(aPos, 1.0); }
        """;

    private const string ShadowFs = """
        out vec4 fragColor;
        void main() { fragColor = vec4(1.0); }
        """;

    private const string Common = """
        vec3 toneMap(vec3 c) {
            c *= 0.85;
            vec3 x = clamp((c * (c * 2.51 + 0.03)) / (c * (c * 2.43 + 0.59) + 0.14), 0.0, 1.0);
            return mix(x * 12.92, 1.055 * pow(x, vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), x));
        }
        vec3 toLinear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c)); }
        uniform sampler2DShadow sShadow;
        uniform mat4 uLightViewProj;
        const vec2 poisson[12] = vec2[](vec2(-0.94, -0.40), vec2(0.95, -0.77), vec2(-0.09, -0.93), vec2(0.34, 0.29),
            vec2(-0.92, 0.46), vec2(-0.38, 0.83), vec2(0.97, 0.57), vec2(0.45, -0.55),
            vec2(-0.26, -0.16), vec2(0.11, 0.97), vec2(-0.6, 0.05), vec2(0.7, 0.1));
        float shadowAt(vec3 p) {
            vec4 c = uLightViewProj * vec4(p, 1.0);
            vec3 s = c.xyz / c.w;
            s.xy = s.xy * 0.5 + 0.5;
            s.z = s.z * 0.5 + 0.5 - 0.0004;
            if (s.x < 0.0 || s.x > 1.0 || s.y < 0.0 || s.y > 1.0) return 1.0;
            float lit = 0.0;
            for (int k = 0; k < 12; k++) lit += texture(sShadow, vec3(s.xy + poisson[k] * (2.2 / 2048.0), s.z));
            return lit / 12.0;
        }
        """;

    private const string BgVs = """
        out vec2 vNdc;
        void main() {
            vec2 p = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2)) * 2.0 - 1.0;
            vNdc = p;
            gl_Position = vec4(p, 0.0, 1.0);
        }
        """;

    private const string BgFs = Common + """
        in vec2 vNdc;
        out vec4 fragColor;
        uniform mat4 uInvViewProj;
        uniform vec3 uTop;
        uniform vec3 uBottom;
        uniform float uFloorY;
        uniform int uHasFloor;
        void main() {
            float t = vNdc.y * 0.5 + 0.5;
            vec3 bg = mix(uBottom, uTop, t);
            if (uHasFloor == 1) {
                vec4 a = uInvViewProj * vec4(vNdc, 0.0, 1.0);
                vec4 b = uInvViewProj * vec4(vNdc, 1.0, 1.0);
                vec3 pa = a.xyz / a.w;
                vec3 pb = b.xyz / b.w;
                vec3 d = pb - pa;
                if (abs(d.y) > 1e-6) {
                    float tt = (uFloorY - pa.y) / d.y;
                    if (tt > 0.0) {
                        vec3 hit = pa + d * tt;
                        float sh = shadowAt(hit + vec3(0.0, 0.3, 0.0));
                        float r = length(hit.xz);
                        float contact = exp(-r * r / (2.0 * 18.0 * 18.0)) * 0.25;
                        float dark = (1.0 - sh) * 0.32 + contact;
                        bg *= 1.0 - clamp(dark, 0.0, 0.6);
                    }
                }
            }
            fragColor = vec4(toneMap(bg), 1.0);
        }
        """;

    private const string MainVs = """
        in vec3 aPos;
        in vec3 aNormal;
        in vec2 aUv;
        in vec4 aTangent;
        in float aAo;
        uniform mat4 uViewProj;
        out vec3 vPos;
        out vec3 vNormal;
        out vec2 vUv;
        out vec4 vTangent;
        out float vAo;
        void main() {
            vPos = aPos; vNormal = aNormal; vUv = aUv; vTangent = aTangent; vAo = aAo;
            gl_Position = uViewProj * vec4(aPos, 1.0);
        }
        """;

    private const string MainFs = Common + """
        in vec3 vPos;
        in vec3 vNormal;
        in vec2 vUv;
        in vec4 vTangent;
        in float vAo;
        out vec4 fragColor;
        uniform vec3 uEye;
        uniform vec3 uKeyDir; uniform vec3 uKeyColor;
        uniform vec3 uFillDir; uniform vec3 uFillColor;
        uniform vec3 uRimDir; uniform vec3 uRimColor;
        uniform vec3 uSky; uniform vec3 uGround;
        uniform vec3 uBase;
        uniform float uRough, uSheen, uF0, uMetal, uNormalStrength, uDetailStrength, uBackFactor;
        uniform int uTwoSided;
        uniform sampler2D sPattern; uniform int uHasPattern; uniform float uPatternTile;
        uniform sampler2D sDetail; uniform sampler2D sNormal; uniform int uHasFabric; uniform float uFabricTile;
        uniform sampler2D sOverlay; uniform int uHasOverlay;
        uniform sampler2D sOverlayHeight; uniform int uHasOverlayHeight;
        uniform vec4 uOverlayRect; uniform vec2 uOverlayTexel;

        const float PI = 3.14159265;
        vec3 direct(vec3 albedo, vec3 n, vec3 v, vec3 l, vec3 lightColor, float rough) {
            float nl = dot(n, l);
            float diff = max(0.0, (nl + 0.3) / 1.3);
            float nv = max(1e-3, dot(n, v));
            vec3 h = normalize(l + v);
            float nh = max(0.0, dot(n, h));
            float vh = max(0.0, dot(v, h));
            float nlc = max(0.0, nl);
            vec3 color = albedo * (diff * (1.0 - uMetal));
            if (nlc > 0.0) {
                float a = max(0.05, rough * rough);
                float a2 = a * a;
                float dd = nh * nh * (a2 - 1.0) + 1.0;
                float dGgx = a2 / (PI * dd * dd);
                float k = a / 2.0;
                float g = nlc / (nlc * (1.0 - k) + k) * (nv / (nv * (1.0 - k) + k));
                vec3 specF0 = mix(vec3(uF0), albedo, uMetal);
                vec3 fres = specF0 + (1.0 - specF0) * pow(1.0 - vh, 5.0);
                color += fres * (dGgx * g / (4.0 * nlc * nv) * nlc);
                if (uSheen > 0.0) {
                    float inv = 1.0 / 0.45;
                    float sin2 = max(0.0, 1.0 - nh * nh);
                    float dCharlie = (2.0 + inv) * pow(sin2, inv * 0.5) / (2.0 * PI);
                    float vis = 1.0 / (4.0 * (nlc + nv - nlc * nv));
                    color += mix(albedo, vec3(1.0), 0.5) * uSheen * (dCharlie * vis * nlc);
                }
            }
            return color * lightColor;
        }

        void main() {
            vec3 n = normalize(vNormal);
            vec3 v = normalize(uEye - vPos);
            bool front = gl_FrontFacing;
            vec3 albedo = uBase;
            float rough = uRough;
            float texAo = 1.0;
            if (uHasPattern == 1) albedo = toLinear(texture(sPattern, vUv / uPatternTile).rgb);
            vec3 t3 = vTangent.xyz - n * dot(n, vTangent.xyz);
            vec3 tan = length(t3) > 1e-5 ? normalize(t3) : vec3(1.0, 0.0, 0.0);
            vec3 bit = cross(n, tan) * (vTangent.w < 0.0 ? -1.0 : 1.0);
            if (uHasFabric == 1) {
                vec2 fuv = vUv / uFabricTile;
                vec4 d = texture(sDetail, fuv);
                albedo *= 1.0 + (d.r * 2.0 - 1.0) * uDetailStrength;
                rough = clamp(d.g * uRough / 0.8, 0.2, 1.0);
                texAo = 1.0 - (0.45 - 0.45 * d.b) * uDetailStrength;
                vec3 nm = texture(sNormal, fuv).rgb * 2.0 - 1.0;
                n = normalize(tan * (nm.x * uNormalStrength) + bit * (-nm.y * uNormalStrength) + n * max(0.2, nm.z));
            }
            if (uHasOverlay == 1) {
                vec2 ouv = (vUv - uOverlayRect.xy) / uOverlayRect.zw;
                if (ouv.x >= 0.0 && ouv.x <= 1.0 && ouv.y >= 0.0 && ouv.y <= 1.0) {
                    vec4 s = texture(sOverlay, ouv);
                    if (s.a > 0.003) {
                        albedo = mix(albedo, toLinear(s.rgb), s.a);
                        rough = rough + (0.6 - rough) * s.a;
                    }
                    if (uHasOverlayHeight == 1) {
                        float h0 = texture(sOverlayHeight, ouv).r;
                        float hx = texture(sOverlayHeight, ouv + vec2(uOverlayTexel.x, 0.0)).r;
                        float hy = texture(sOverlayHeight, ouv + vec2(0.0, uOverlayTexel.y)).r;
                        n = normalize(n - tan * ((hx - h0) * 1.6) - bit * ((hy - h0) * 1.6));
                    }
                }
            }
            if (!front) { n = -n; albedo *= uBackFactor; }
            float ndv = dot(n, v);
            if (ndv < 0.0) n = normalize(n - v * (ndv * 1.05));
            float ao = vAo;
            float sh = shadowAt(vPos + n * 0.3);
            vec3 col = albedo * mix(uGround, uSky, n.y * 0.5 + 0.5) * (ao * texAo);
            col += direct(albedo, n, v, uKeyDir, uKeyColor * sh, rough);
            col += direct(albedo, n, v, uFillDir, uFillColor, rough) * (0.5 + 0.5 * ao);
            col += direct(albedo, n, v, uRimDir, uRimColor, rough) * ao;
            fragColor = vec4(toneMap(col), 1.0);
        }
        """;
}

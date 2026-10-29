// ============================================================================
//  OTT Labs - Wireframe Shader Setup Window
//  One-stop editor for the VR Phone Hologram Wireframe Auto shader.
//
//  Menu:  OTT Labs > Wireframe Shader > Wireframe Setup
//
//  Sections
//  --------
//  Textures   - generate the noise texture and CC-baked colour ramp
//  Wireframe Mask  - rasterise mesh edges into UV space (legacy mask shader)
//  Barycentric UV2 - bake per-triangle bary coords into UV2
// ============================================================================
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace OTTLabs
{
    public class WireframeShaderSetupWindow : EditorWindow
    {
        // -- Menu -------------------------------------------------------------

        [MenuItem("OTT Labs/Wireframe Shader/Wireframe Setup")]
        static void Open()
        {
            var win = GetWindow<WireframeShaderSetupWindow>("Wireframe Setup");
            win.minSize = new Vector2(340, 460);
        }

        // -- Paths -------------------------------------------------------------

        const string k_FallbackPackageRoot = "Assets/OTT Labs/VR Phone World Edition";
        const string k_BaryUV2Suffix       = "_BaryUV2";

        static string s_packageRoot;

        /// Package root folder, resolved from this window's own script asset path.
        static string PackageRoot => string.IsNullOrEmpty(s_packageRoot) ? k_FallbackPackageRoot : s_packageRoot;

        static string k_DefaultTexDir => PackageRoot + "/Textures";
        static string k_MeshDir       => PackageRoot + "/Meshes";

        // -- EditorPrefs -------------------------------------------------------

        const string k_PrefNoiseSize  = "OTTLabs.HologramGen.NoiseSize";
        const string k_PrefMaskSize   = "OTTLabs.HologramGen.MaskSize";
        const string k_PrefBrightness = "OTTLabs.HologramGen.Brightness";
        const string k_PrefContrast   = "OTTLabs.HologramGen.Contrast";
        const string k_PrefSaturation = "OTTLabs.HologramGen.Saturation";
        const string k_PrefHueShift   = "OTTLabs.HologramGen.HueShift";
        const string k_PrefTexDir     = "OTTLabs.HologramGen.TexDir";

        // -- Constants --------------------------------------------------------

        static readonly int[]    k_SizeValues = { 256, 512, 1024, 2048, 4096 };
        static readonly string[] k_SizeLabels = { "256", "512", "1024", "2048", "4096" };

        const int   k_RampWidth     = 256;
        const float k_LineHalfWidth = 1.8f;

        static readonly Vector2[] k_BaryTable =
        {
            new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f),
        };

        // -- Window state ------------------------------------------------------

        // settings
        int          _noiseSizeIdx, _maskSizeIdx;
        float        _brightness, _contrast, _saturation, _hueShift;
        string       _texDir;
        DefaultAsset _texDirAsset;

        // ui
        Vector2 _scroll;
        string  _status = "";
        bool    _statusIsError;

        // section foldouts
        bool _showTextures  = true;
        bool _showWireMask  = true;
        bool _showBaryUV2   = true;

        // -- Lifecycle ---------------------------------------------------------

        void OnEnable()
        {
            ResolvePackageRoot();
            LoadPrefs();
        }

        void ResolvePackageRoot()
        {
            string scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            int editorIdx = string.IsNullOrEmpty(scriptPath)
                ? -1
                : scriptPath.LastIndexOf("/Editor/", System.StringComparison.Ordinal);
            s_packageRoot = editorIdx > 0 ? scriptPath.Substring(0, editorIdx) : null;
        }

        void OnSelectionChange() => Repaint();

        void LoadPrefs()
        {
            _noiseSizeIdx = SizeIndex(EditorPrefs.GetInt  (k_PrefNoiseSize,  512),  1);
            _maskSizeIdx  = SizeIndex(EditorPrefs.GetInt  (k_PrefMaskSize,   1024), 2);
            _brightness   = EditorPrefs.GetFloat(k_PrefBrightness, 1.0f);
            _contrast     = EditorPrefs.GetFloat(k_PrefContrast,   1.0f);
            _saturation   = EditorPrefs.GetFloat(k_PrefSaturation, 1.3f);
            _hueShift     = EditorPrefs.GetFloat(k_PrefHueShift,   0.0f);
            _texDir       = EditorPrefs.GetString(k_PrefTexDir,    k_DefaultTexDir);
            _texDirAsset  = AssetDatabase.LoadAssetAtPath<DefaultAsset>(_texDir);
        }

        void SavePrefs()
        {
            EditorPrefs.SetInt   (k_PrefNoiseSize,  k_SizeValues[_noiseSizeIdx]);
            EditorPrefs.SetInt   (k_PrefMaskSize,   k_SizeValues[_maskSizeIdx]);
            EditorPrefs.SetFloat (k_PrefBrightness, _brightness);
            EditorPrefs.SetFloat (k_PrefContrast,   _contrast);
            EditorPrefs.SetFloat (k_PrefSaturation, _saturation);
            EditorPrefs.SetFloat (k_PrefHueShift,   _hueShift);
            EditorPrefs.SetString(k_PrefTexDir,     _texDir);
        }

        static int SizeIndex(int value, int fallback)
        {
            int idx = System.Array.IndexOf(k_SizeValues, value);
            return idx >= 0 ? idx : fallback;
        }

        // -- GUI ---------------------------------------------------------------

        void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
            EditorGUILayout.Space(4);

            // -- Textures -----------------------------------------------------
            _showTextures = EditorGUILayout.BeginFoldoutHeaderGroup(_showTextures, "Textures");
            if (_showTextures)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUILayout.LabelField("Output Folder", EditorStyles.boldLabel);
                    var newAsset = (DefaultAsset)EditorGUILayout.ObjectField(
                        _texDirAsset, typeof(DefaultAsset), false);
                    if (newAsset != _texDirAsset)
                    {
                        string path = AssetDatabase.GetAssetPath(newAsset);
                        if (newAsset == null || AssetDatabase.IsValidFolder(path))
                        {
                            _texDirAsset = newAsset;
                            _texDir      = path ?? k_DefaultTexDir;
                            SavePrefs();
                        }
                        else
                        {
                            SetStatus("Please select a folder, not an asset.", error: true);
                        }
                    }
                    EditorGUILayout.Space(4);

                    _noiseSizeIdx = EditorGUILayout.Popup("Noise Texture Size", _noiseSizeIdx, k_SizeLabels);

                    EditorGUILayout.Space(4);
                    EditorGUILayout.LabelField("Color Correction  (baked into ramp)", EditorStyles.boldLabel);
                    _brightness = EditorGUILayout.Slider("Brightness", _brightness, 0f, 3f);
                    _contrast   = EditorGUILayout.Slider("Contrast",   _contrast,   0f, 3f);
                    _saturation = EditorGUILayout.Slider("Saturation", _saturation, 0f, 3f);
                    _hueShift   = EditorGUILayout.Slider("Hue Shift",  _hueShift,   0f, 1f);
                    EditorGUILayout.Space(2);
                    EditorGUILayout.HelpBox("Regenerate after changing CC values.", MessageType.Info);
                    EditorGUILayout.Space(4);

                    if (GUILayout.Button("Generate Noise + Ramp"))
                    {
                        SavePrefs();
                        DoGenerateTextures();
                    }
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();

            EditorGUILayout.Space(6);

            // -- Wireframe Mask ------------------------------------------------
            _showWireMask = EditorGUILayout.BeginFoldoutHeaderGroup(_showWireMask, "Wireframe Mask (PC / Mobile Shader)");
            if (_showWireMask)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    _maskSizeIdx = EditorGUILayout.Popup("Mask Texture Size", _maskSizeIdx, k_SizeLabels);

                    var activeMesh = GetActiveMesh();
                    using (new EditorGUI.DisabledScope(activeMesh == null))
                    {
                        EditorGUILayout.LabelField(
                            activeMesh != null ? $"Active: {activeMesh.name}" : "No mesh selected",
                            EditorStyles.miniLabel);

                        if (activeMesh != null && (activeMesh.uv == null || activeMesh.uv.Length == 0))
                            EditorGUILayout.HelpBox("Mesh has no UV0 -- unwrap it first.", MessageType.Warning);

                        if (GUILayout.Button("Bake Wireframe Mask"))
                        {
                            SavePrefs();
                            DoBakeWireframeMask(activeMesh);
                        }
                    }
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();

            EditorGUILayout.Space(6);

            // -- Barycentric UV2 -----------------------------------------------
            _showBaryUV2 = EditorGUILayout.BeginFoldoutHeaderGroup(_showBaryUV2, "Barycentric UV2  (PC shader)");
            if (_showBaryUV2)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    var meshObjs = GetMeshSelection();
                    using (new EditorGUI.DisabledScope(meshObjs.Count == 0))
                    {
                        EditorGUILayout.LabelField(
                            meshObjs.Count > 0
                                ? $"{meshObjs.Count} object(s) with mesh selected"
                                : "No mesh objects selected",
                            EditorStyles.miniLabel);

                        if (GUILayout.Button("Bake Barycentric UV2"))
                        {
                            SavePrefs();
                            DoBakeBarycentricUV2(meshObjs);
                        }
                        if (GUILayout.Button("Rebake Barycentric UV2"))
                        {
                            SavePrefs();
                            DoRebakeBarycentricUV2(meshObjs);
                        }
                        if (GUILayout.Button("Remove Barycentric UV2"))
                        {
                            DoRemoveBarycentricUV2(meshObjs);
                        }
                    }
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();

            // -- Status --------------------------------------------------------
            if (!string.IsNullOrEmpty(_status))
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox(_status,
                    _statusIsError ? MessageType.Error : MessageType.None);
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.EndScrollView();
        }

        // -- UI helpers --------------------------------------------------------

        void SetStatus(string msg, bool error = false)
        {
            _status      = msg;
            _statusIsError = error;
            Repaint();
        }

        // -- Selection helpers -------------------------------------------------

        static Mesh GetActiveMesh()
        {
            if (Selection.activeGameObject == null) return null;
            return GetMeshFromGO(Selection.activeGameObject).mesh;
        }

        static List<GameObject> GetMeshSelection()
        {
            var result = new List<GameObject>();
            foreach (var go in Selection.gameObjects)
                if (GetMeshFromGO(go).mesh != null) result.Add(go);
            return result;
        }

        static (Mesh mesh, bool skinned) GetMeshFromGO(GameObject go)
        {
            var mf = go.GetComponent<MeshFilter>();
            if (mf  != null && mf.sharedMesh  != null) return (mf.sharedMesh,  false);
            var smr = go.GetComponent<SkinnedMeshRenderer>();
            if (smr != null && smr.sharedMesh != null) return (smr.sharedMesh, true);
            return (null, false);
        }

        // -- Operations --------------------------------------------------------

        void DoGenerateTextures()
        {
            int    noiseSize  = k_SizeValues[_noiseSizeIdx];
            string noisePath  = _texDir + "/Hologram_Noise.png";
            string rampPath   = _texDir + "/Hologram_ColorRamp.png";
            EnsureDir(_texDir);
            SavePng(BuildNoiseTexture(noiseSize), noisePath);
            SavePng(BuildColorRamp(),             rampPath);
            AssetDatabase.Refresh();
            ConfigureNoise(noisePath, noiseSize);
            ConfigureRamp(rampPath);
            AssetDatabase.SaveAssets();
            SetStatus($"Generated noise ({noiseSize}px) and colour ramp -> {_texDir}");
            Debug.Log("[OTT Labs] " + _status);
        }

        void DoBakeWireframeMask(Mesh mesh)
        {
            if (mesh == null) return;
            if (mesh.uv == null || mesh.uv.Length == 0)
            {
                SetStatus($"'{mesh.name}' has no UV0.", error: true);
                return;
            }
            int    maskSize     = k_SizeValues[_maskSizeIdx];
            string wireMaskPath = _texDir + "/Hologram_WireframeMask.png";
            EnsureDir(_texDir);
            SavePng(BakeWireframeMask(mesh, maskSize), wireMaskPath);
            AssetDatabase.Refresh();
            ConfigureWireframeMask(wireMaskPath, maskSize);
            AssetDatabase.SaveAssets();
            SetStatus($"Wireframe mask baked from '{mesh.name}' -> {wireMaskPath}");
            Debug.Log("[OTT Labs] " + _status);
        }

        void DoBakeBarycentricUV2(List<GameObject> targets)
        {
            int baked = 0, skipped = 0;
            for (int t = 0; t < targets.Count; t++)
            {
                var go = targets[t];
                EditorUtility.DisplayProgressBar(
                    "OTT Labs - Baking Barycentric UV2", go.name, (float)t / targets.Count);

                var (mesh, skinned) = GetMeshFromGO(go);
                if (mesh.name.EndsWith(k_BaryUV2Suffix)) { skipped++; continue; }

                Mesh bakedMesh = BuildBakedMesh(mesh);
                string path    = SaveMeshAsset(bakedMesh, mesh.name);

                if (skinned)
                {
                    var smr = go.GetComponent<SkinnedMeshRenderer>();
                    Undo.RecordObject(smr, "Bake Barycentric UV2");
                    smr.sharedMesh = bakedMesh;
                }
                else
                {
                    var mf = go.GetComponent<MeshFilter>();
                    Undo.RecordObject(mf, "Bake Barycentric UV2");
                    mf.sharedMesh = bakedMesh;
                }
                Debug.Log($"[OTT Labs] Baked '{mesh.name}' -> {path}  " +
                          $"({mesh.vertexCount} -> {bakedMesh.vertexCount} verts)");
                baked++;
            }
            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            SetStatus(baked > 0
                ? $"UV2 bake: {baked} mesh(es) baked" +
                  (skipped > 0 ? $", {skipped} skipped (already baked)." : ".")
                : "Nothing baked -- all selected meshes were already baked.");
        }

        void DoRebakeBarycentricUV2(List<GameObject> targets)
        {
            int baked = 0;
            for (int t = 0; t < targets.Count; t++)
            {
                var go = targets[t];
                EditorUtility.DisplayProgressBar(
                    "OTT Labs - Rebaking Barycentric UV2", go.name, (float)t / targets.Count);

                var (mesh, skinned) = GetMeshFromGO(go);
                Mesh bakedMesh = BuildBakedMesh(mesh);
                var (savedMesh, path) = SaveMeshAssetForce(bakedMesh, mesh);

                if (skinned)
                {
                    var smr = go.GetComponent<SkinnedMeshRenderer>();
                    Undo.RecordObject(smr, "Rebake Barycentric UV2");
                    smr.sharedMesh = savedMesh;
                }
                else
                {
                    var mf = go.GetComponent<MeshFilter>();
                    Undo.RecordObject(mf, "Rebake Barycentric UV2");
                    mf.sharedMesh = savedMesh;
                }
                Debug.Log($"[OTT Labs] Rebaked '{mesh.name}' -> {path}  " +
                          $"({mesh.vertexCount} -> {bakedMesh.vertexCount} verts)");
                baked++;
            }
            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            SetStatus(baked > 0
                ? $"UV2 rebake: {baked} mesh(es) rebaked."
                : "Nothing to rebake -- no mesh objects selected.");
        }

        void DoRemoveBarycentricUV2(List<GameObject> targets)
        {
            int restored = 0, notBaked = 0, notFound = 0;
            foreach (var go in targets)
            {
                var (mesh, skinned) = GetMeshFromGO(go);
                if (!mesh.name.EndsWith(k_BaryUV2Suffix)) { notBaked++; continue; }

                string originalName = mesh.name[..^k_BaryUV2Suffix.Length];
                Mesh original = FindMeshByName(originalName);
                if (original == null) { notFound++; continue; }

                if (skinned)
                {
                    var smr = go.GetComponent<SkinnedMeshRenderer>();
                    Undo.RecordObject(smr, "Remove Barycentric UV2");
                    smr.sharedMesh = original;
                }
                else
                {
                    var mf = go.GetComponent<MeshFilter>();
                    Undo.RecordObject(mf, "Remove Barycentric UV2");
                    mf.sharedMesh = original;
                }
                Debug.Log($"[OTT Labs] Restored '{go.name}' -> '{original.name}'");
                restored++;
            }

            var parts = new List<string>();
            if (restored > 0) parts.Add($"{restored} restored");
            if (notBaked  > 0) parts.Add($"{notBaked} skipped (not baked)");
            if (notFound  > 0) parts.Add($"{notFound} failed (original mesh not found in project)");
            SetStatus(parts.Count > 0 ? string.Join(", ", parts) + "." : "Nothing to remove.",
                error: notFound > 0);
        }

        static Mesh FindMeshByName(string name)
        {
            string[] guids = AssetDatabase.FindAssets("t:Mesh " + name);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (obj is Mesh m && m.name == name) return m;
            }
            return null;
        }

        // -- Texture generation ------------------------------------------------

        static Texture2D BuildNoiseTexture(int sz)
        {
            var tex    = new Texture2D(sz, sz, TextureFormat.RGBA32, mipChain: true);
            var pixels = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float u = (float)x / sz, v = (float)y / sz;
                pixels[y * sz + x] = new Color(
                    FBM(u * 1.00f,        v * 1.00f,        0f,   0f),
                    FBM(u * 1.50f + 100f, v * 1.50f + 200f, 100f, 200f),
                    FBM(u * 0.75f + 300f, v * 0.75f + 100f, 300f, 100f), 1f);
            }
            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: true);
            return tex;
        }

        Texture2D BuildColorRamp()
        {
            var tex  = new Texture2D(k_RampWidth, 1, TextureFormat.RGBA32, mipChain: false);
            var keys = new (float t, float r, float g, float b)[]
            {
                (0.00f, 0.00f, 0.00f, 0.00f),
                (0.20f, 0.02f, 0.12f, 0.15f),
                (0.40f, 0.05f, 0.38f, 0.45f),
                (0.60f, 0.15f, 0.75f, 0.90f),
                (0.80f, 0.40f, 0.95f, 1.00f),
                (1.00f, 1.00f, 1.00f, 1.00f),
            };
            var pixels = new Color[k_RampWidth];
            for (int x = 0; x < k_RampWidth; x++)
            {
                float t = (float)x / (k_RampWidth - 1);
                pixels[x] = ApplyCC(new Color(
                    SampleRamp(keys, t, 1),
                    SampleRamp(keys, t, 2),
                    SampleRamp(keys, t, 3), 1f));
            }
            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false);
            return tex;
        }

        Color ApplyCC(Color c)
        {
            float r = Mathf.Clamp01((c.r * _brightness - 0.5f) * _contrast + 0.5f);
            float g = Mathf.Clamp01((c.g * _brightness - 0.5f) * _contrast + 0.5f);
            float b = Mathf.Clamp01((c.b * _brightness - 0.5f) * _contrast + 0.5f);
            Color.RGBToHSV(new Color(r, g, b), out float h, out float s, out float v);
            h = Mathf.Repeat(h + _hueShift, 1f);
            s = Mathf.Clamp01(s * _saturation);
            return Color.HSVToRGB(h, s, v);
        }

        // -- Wireframe mask baking ---------------------------------------------

        static Texture2D BakeWireframeMask(Mesh mesh, int size)
        {
            float[]   buf   = new float[size * size];
            int[]     tris  = mesh.triangles;
            Vector2[] uvs   = mesh.uv;
            int       uvLen = uvs.Length;

            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                if (i0 >= uvLen || i1 >= uvLen || i2 >= uvLen) continue;
                DrawSoftLine(buf, size, uvs[i0], uvs[i1]);
                DrawSoftLine(buf, size, uvs[i1], uvs[i2]);
                DrawSoftLine(buf, size, uvs[i2], uvs[i0]);
            }

            var tex    = new Texture2D(size, size, TextureFormat.R8, mipChain: true);
            var pixels = new Color[size * size];
            for (int j = 0; j < buf.Length; j++)
            {
                float v = Mathf.Clamp01(buf[j]);
                pixels[j] = new Color(v, v, v, 1f);
            }
            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: true);
            return tex;
        }

        static void DrawSoftLine(float[] buf, int size, Vector2 a, Vector2 b)
        {
            float hw = k_LineHalfWidth;
            float ax = a.x * size, ay = a.y * size;
            float bx = b.x * size, by = b.y * size;

            int minX = Mathf.Max(0,      Mathf.FloorToInt(Mathf.Min(ax, bx) - hw - 1));
            int maxX = Mathf.Min(size-1, Mathf.CeilToInt (Mathf.Max(ax, bx) + hw + 1));
            int minY = Mathf.Max(0,      Mathf.FloorToInt(Mathf.Min(ay, by) - hw - 1));
            int maxY = Mathf.Min(size-1, Mathf.CeilToInt (Mathf.Max(ay, by) + hw + 1));

            for (int py = minY; py <= maxY; py++)
            for (int px = minX; px <= maxX; px++)
            {
                float d = PointToSegmentDist(px + 0.5f, py + 0.5f, ax, ay, bx, by);
                float v = 1f - Mathf.SmoothStep(hw * 0.4f, hw, d);
                if (v > 0f)
                {
                    int idx = py * size + px;
                    if (v > buf[idx]) buf[idx] = v;
                }
            }
        }

        static float PointToSegmentDist(float px, float py,
                                         float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            float lenSq = dx * dx + dy * dy;
            float t = lenSq < 1e-10f ? 0f
                    : Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / lenSq);
            float cx = ax + t * dx, cy = ay + t * dy;
            float ex = px - cx,     ey = py - cy;
            return Mathf.Sqrt(ex * ex + ey * ey);
        }

        // -- Barycentric UV2 baking --------------------------------------------

        static Mesh BuildBakedMesh(Mesh src)
        {
            Vector3[] srcPos      = src.vertices;
            Vector3[] srcNormals  = src.normals;
            Vector4[] srcTangents = src.tangents;
            Color[]   srcColors   = src.colors;
            Vector2[] srcUV0      = src.uv;
            Vector2[] srcUV3      = src.uv3;
            Vector2[] srcUV4      = src.uv4;

            bool hasNormals  = srcNormals.Length  > 0;
            bool hasTangents = srcTangents.Length > 0;
            bool hasColors   = srcColors.Length   > 0;
            bool hasUV0      = srcUV0.Length      > 0;
            bool hasUV3      = srcUV3.Length      > 0;
            bool hasUV4      = srcUV4.Length      > 0;

            int[] allTris     = src.triangles;
            int   newVertCount = allTris.Length;

            Vector3[] newPos      = new Vector3[newVertCount];
            Vector3[] newNormals  = hasNormals  ? new Vector3[newVertCount] : null;
            Vector4[] newTangents = hasTangents ? new Vector4[newVertCount] : null;
            Color[]   newColors   = hasColors   ? new Color[newVertCount]   : null;
            Vector2[] newUV0      = hasUV0      ? new Vector2[newVertCount] : null;
            Vector2[] newBary     = new Vector2[newVertCount];
            Vector2[] newUV3      = hasUV3      ? new Vector2[newVertCount] : null;
            Vector2[] newUV4      = hasUV4      ? new Vector2[newVertCount] : null;

            for (int i = 0; i < allTris.Length; i++)
            {
                int si    = allTris[i];
                newPos[i]  = srcPos[si];
                newBary[i] = k_BaryTable[i % 3];
                if (hasNormals)  newNormals[i]  = srcNormals[si];
                if (hasTangents) newTangents[i] = srcTangents[si];
                if (hasColors)   newColors[i]   = srcColors[si];
                if (hasUV0)      newUV0[i]      = srcUV0[si];
                if (hasUV3)      newUV3[i]      = srcUV3[si];
                if (hasUV4)      newUV4[i]      = srcUV4[si];
            }

            var dst = new Mesh
            {
                name        = src.name + k_BaryUV2Suffix,
                indexFormat = newVertCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            dst.vertices = newPos;
            if (hasNormals)  dst.normals  = newNormals;
            if (hasTangents) dst.tangents = newTangents;
            if (hasColors)   dst.colors   = newColors;
            if (hasUV0)      dst.uv       = newUV0;
            dst.uv2 = newBary;
            if (hasUV3) dst.uv3 = newUV3;
            if (hasUV4) dst.uv4 = newUV4;

            dst.subMeshCount = src.subMeshCount;
            int offset = 0;
            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                int count  = src.GetSubMesh(sm).indexCount;
                var smTris = new int[count];
                for (int i = 0; i < count; i++) smTris[i] = offset + i;
                dst.SetTriangles(smTris, sm);
                offset += count;
            }
            dst.RecalculateBounds();
            return dst;
        }

        static string SaveMeshAsset(Mesh mesh, string srcName)
        {
            EnsureDir(k_MeshDir);
            string baseName = srcName + k_BaryUV2Suffix;
            string path     = $"{k_MeshDir}/{baseName}.asset";
            int    attempt  = 1;
            while (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null)
                path = $"{k_MeshDir}/{baseName}_{attempt++}.asset";
            AssetDatabase.CreateAsset(mesh, path);
            return path;
        }

        static (Mesh result, string path) SaveMeshAssetForce(Mesh newMesh, Mesh srcMesh)
        {
            EnsureDir(k_MeshDir);
            string existingPath = AssetDatabase.GetAssetPath(srcMesh);
            if (!string.IsNullOrEmpty(existingPath) && existingPath.StartsWith(k_MeshDir))
            {
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(existingPath);
                if (existing != null)
                {
                    EditorUtility.CopySerialized(newMesh, existing);
                    EditorUtility.SetDirty(existing);
                    return (existing, existingPath);
                }
            }
            string srcName = srcMesh.name.EndsWith(k_BaryUV2Suffix)
                ? srcMesh.name[..^k_BaryUV2Suffix.Length]
                : srcMesh.name;
            string path = $"{k_MeshDir}/{srcName}{k_BaryUV2Suffix}.asset";
            AssetDatabase.CreateAsset(newMesh, path);
            return (newMesh, path);
        }

        // -- Noise math --------------------------------------------------------

        static float FBM(float x, float y, float ox, float oy)
        {
            float v = 0f, a = 0.5f;
            v += ValueNoise(x,      y,      ox, oy) * a; a *= 0.5f;
            v += ValueNoise(x * 2f, y * 2f, ox, oy) * a; a *= 0.5f;
            v += ValueNoise(x * 4f, y * 4f, ox, oy) * a;
            return v / 0.875f;
        }

        static float ValueNoise(float x, float y, float ox, float oy)
        {
            int   ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(
                Mathf.Lerp(Hash(ix,   iy,   ox, oy), Hash(ix + 1, iy,     ox, oy), fx),
                Mathf.Lerp(Hash(ix,   iy+1, ox, oy), Hash(ix + 1, iy + 1, ox, oy), fx), fy);
        }

        static float Hash(int x, int y, float ox, float oy)
        {
            int n = (int)(x * 1619 + y * 31337 + (int)(ox * 7 + oy * 13));
            n = (n << 13) ^ n;
            int m = (n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff;
            return m / (float)0x7fffffff;
        }

        static float SampleRamp((float t, float r, float g, float b)[] keys, float t, int ch)
        {
            for (int i = 0; i < keys.Length - 1; i++)
            {
                if (t <= keys[i + 1].t)
                {
                    float span = keys[i + 1].t - keys[i].t;
                    float s    = span < 1e-6f ? 0f : (t - keys[i].t) / span;
                    s = s * s * (3f - 2f * s);
                    float va = ch == 1 ? keys[i].r     : ch == 2 ? keys[i].g     : keys[i].b;
                    float vb = ch == 1 ? keys[i+1].r   : ch == 2 ? keys[i+1].g   : keys[i+1].b;
                    return Mathf.Lerp(va, vb, s);
                }
            }
            var last = keys[keys.Length - 1];
            return ch == 1 ? last.r : ch == 2 ? last.g : last.b;
        }

        // -- Asset helpers -----------------------------------------------------

        static void EnsureDir(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            string folder = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureDir(parent);
            AssetDatabase.CreateFolder(parent, folder);
        }

        static void SavePng(Texture2D tex, string assetPath)
        {
            string full = Path.Combine(
                Path.GetDirectoryName(Application.dataPath),
                assetPath.Replace('/', Path.DirectorySeparatorChar));
            File.WriteAllBytes(full, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static void ConfigureNoise(string path, int size)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType        = TextureImporterType.Default;
            imp.sRGBTexture        = false;
            imp.mipmapEnabled      = true;
            imp.filterMode         = FilterMode.Bilinear;
            imp.wrapMode           = TextureWrapMode.Repeat;
            imp.maxTextureSize     = size;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
        }

        static void ConfigureRamp(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType        = TextureImporterType.Default;
            imp.sRGBTexture        = true;
            imp.mipmapEnabled      = false;
            imp.filterMode         = FilterMode.Bilinear;
            imp.wrapMode           = TextureWrapMode.Clamp;
            imp.maxTextureSize     = 256;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
        }

        static void ConfigureWireframeMask(string path, int size)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType        = TextureImporterType.Default;
            imp.sRGBTexture        = false;
            imp.mipmapEnabled      = true;
            imp.filterMode         = FilterMode.Bilinear;
            imp.wrapMode           = TextureWrapMode.Clamp;
            imp.maxTextureSize     = size;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
        }
    }
}

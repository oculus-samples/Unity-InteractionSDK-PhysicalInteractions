/*
 * Copyright (c) Meta Platforms, Inc. and affiliates.
 * All rights reserved.
 *
 * Licensed under the Oculus SDK License Agreement (the "License");
 * you may not use the Oculus SDK except in compliance with the License,
 * which is provided at the time of installation or download, or which
 * otherwise accompanies this software in either electronic or hard copy form.
 *
 * You may obtain a copy of the License at
 *
 * https://developer.oculus.com/licenses/oculussdk/
 *
 * Unless required by applicable law or agreed to in writing, the Oculus SDK
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// GPU-instanced debug drawing for lines, spheres and the shapes built from them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Shapes live for one frame, so a call has to be repeated every frame to stay visible.
    /// Everything queued in a frame renders in two instanced draw calls, which is what makes this
    /// usable on device where <see cref="Debug.DrawLine(Vector3, Vector3)"/> is not.
    /// </para>
    /// <para>
    /// Place a DebugDraw in the scene with a material using the
    /// <c>PhysicalInteractions/DebugDrawShader</c> shader and GPU instancing enabled. An instance
    /// is created on demand if none exists, but it can only find a shader through
    /// <see cref="Shader.Find"/>, which is unreliable in a player build.
    /// </para>
    /// </remarks>
    // Runs after everything else so a frame's draw calls are all in before they are rendered.
    [DefaultExecutionOrder(10000)]
    public class DebugDraw : MonoBehaviour
    {
        private const string ShaderName = "PhysicalInteractions/DebugDrawShader";
        private const string BaseColorProperty = "_BaseColor";
        private const int CircleSegments = 20;

        /// <summary>Below this length a line has no usable direction to orient along.</summary>
        private const float MinimumLineLength = 0.0001f;

        /// <summary>Lines shorter than this still render, so a degenerate line stays visible.</summary>
        private const float MinimumRenderedLineLength = 0.001f;

        /// <summary>Spheres smaller than this still render, so a degenerate marker stays visible.</summary>
        private const float MinimumRenderedSphereRadius = 0.0025f;

        [Header("Rendering")]
        [SerializeField, Optional]
        [Tooltip("Material using the DebugDrawShader, with GPU instancing enabled.")]
        private Material _material = null;

        private Mesh _cubeMesh;
        private Mesh _sphereMesh;
        private Matrix4x4[] _lineMatrices;
        private Matrix4x4[] _sphereMatrices;
        private Vector4[] _lineColors;
        private Vector4[] _sphereColors;
        private MaterialPropertyBlock _linePropertyBlock;
        private MaterialPropertyBlock _spherePropertyBlock;
        private bool _materialWarningLogged;

        protected bool _started = false;

        private readonly List<(Vector3 start, Vector3 end, float thickness, Color color)> _lines = new();
        private readonly List<(Vector3 position, float radius, Color color)> _spheres = new();

        private static DebugDraw _instance;

        /// <summary>
        /// The scene's DebugDraw, created on demand if there is not one already.
        /// </summary>
        public static DebugDraw Instance
        {
            get
            {
                if (_instance != null)
                {
                    return _instance;
                }

                _instance = FindAnyObjectByType<DebugDraw>();
                if (_instance != null)
                {
                    return _instance;
                }

                _instance = new GameObject(nameof(DebugDraw)).AddComponent<DebugDraw>();
                _instance.gameObject.hideFlags = HideFlags.HideAndDontSave;
                DontDestroyOnLoad(_instance);

                Shader shader = Shader.Find(ShaderName);
                if (shader != null)
                {
                    _instance._material = new Material(shader) { enableInstancing = true };
                }

                return _instance;
            }
        }

        /// <summary>
        /// Queues a line between two world-space points.
        /// </summary>
        public void DrawLine(Vector3 start, Vector3 end, float thickness, Color color)
        {
            if (!EnsureMaterial())
            {
                return;
            }

            _lines.Add((start, end, thickness, color));
        }

        /// <summary>
        /// Queues a solid sphere at a world-space position.
        /// </summary>
        public void DrawSphere(Vector3 position, float radius, Color color)
        {
            if (!EnsureMaterial())
            {
                return;
            }

            _spheres.Add((position, radius, color));
        }

        /// <summary>
        /// Queues a set of axes for a world-space pose, in Unity's convention: red X, green Y,
        /// blue Z, with a marker at the origin.
        /// </summary>
        public void DrawPose(Pose worldPose, float size = 0.01f, float thickness = 0.002f)
        {
            if (!EnsureMaterial())
            {
                return;
            }

            DrawSphere(worldPose.position, size / 4f, Color.yellow);
            DrawLine(worldPose.position, worldPose.position + worldPose.rotation * Vector3.right * size, thickness, Color.red);
            DrawLine(worldPose.position, worldPose.position + worldPose.rotation * Vector3.up * size, thickness, Color.green);
            DrawLine(worldPose.position, worldPose.position + worldPose.rotation * Vector3.forward * size, thickness, Color.blue);
        }

        /// <summary>
        /// Queues a ray between two world-space points, marked at its origin.
        /// </summary>
        public void DrawRay(Vector3 start, Vector3 end, float thickness, Color color)
        {
            if (!EnsureMaterial())
            {
                return;
            }

            Vector3 toEnd = end - start;
            DrawRay(new Ray(start, toEnd.normalized), toEnd.magnitude, thickness, color);
        }

        /// <summary>
        /// Queues a ray of a given length, marked at its origin.
        /// </summary>
        public void DrawRay(Ray worldRay, float distance, float thickness, Color color)
        {
            if (!EnsureMaterial())
            {
                return;
            }

            DrawSphere(worldRay.origin, thickness * 1.25f, color);
            DrawLine(worldRay.origin, worldRay.origin + worldRay.direction * distance, thickness, color);
        }

        /// <summary>
        /// Queues the twelve edges of an oriented box.
        /// </summary>
        public void DrawWireBox(Pose worldPose, Vector3 size, float thickness, Color color)
        {
            if (!EnsureMaterial())
            {
                return;
            }

            Vector3 half = size * 0.5f;
            Vector3 right = worldPose.right * half.x;
            Vector3 up = worldPose.up * half.y;
            Vector3 forward = worldPose.forward * half.z;

            Vector3 p1 = worldPose.position + right + up + forward;
            Vector3 p2 = worldPose.position + right + up - forward;
            Vector3 p3 = worldPose.position + right - up + forward;
            Vector3 p4 = worldPose.position + right - up - forward;
            Vector3 p5 = worldPose.position - right + up + forward;
            Vector3 p6 = worldPose.position - right + up - forward;
            Vector3 p7 = worldPose.position - right - up + forward;
            Vector3 p8 = worldPose.position - right - up - forward;

            DrawLine(p1, p2, thickness, color);
            DrawLine(p1, p3, thickness, color);
            DrawLine(p2, p4, thickness, color);
            DrawLine(p3, p4, thickness, color);
            DrawLine(p5, p6, thickness, color);
            DrawLine(p5, p7, thickness, color);
            DrawLine(p6, p8, thickness, color);
            DrawLine(p7, p8, thickness, color);
            DrawLine(p1, p5, thickness, color);
            DrawLine(p2, p6, thickness, color);
            DrawLine(p3, p7, thickness, color);
            DrawLine(p4, p8, thickness, color);
        }

        /// <summary>
        /// Queues a circle lying in the XY plane of <paramref name="worldPose"/>.
        /// </summary>
        public void DrawWireCircle(Pose worldPose, float radius, float thickness, Color color)
        {
            if (!EnsureMaterial())
            {
                return;
            }

            Vector3 lastPoint = worldPose.right * radius;
            Quaternion step = Quaternion.AngleAxis(360f / CircleSegments, worldPose.forward);
            for (int i = 0; i < CircleSegments; ++i)
            {
                Vector3 nextPoint = step * lastPoint;
                DrawLine(worldPose.position + lastPoint, worldPose.position + nextPoint, thickness, color);
                lastPoint = nextPoint;
            }
        }

        /// <summary>
        /// Queues a sphere as three orthogonal circles.
        /// </summary>
        public void DrawWireSphere(Pose worldPose, float radius, float thickness, Color color)
        {
            DrawWireSphere(worldPose, radius, thickness, color, color, color);
        }

        /// <summary>
        /// Queues a sphere as three orthogonal circles, one color per plane, so its orientation
        /// is readable.
        /// </summary>
        public void DrawWireSphere(Pose worldPose, float radius, float thickness, Color color1, Color color2, Color color3)
        {
            if (!EnsureMaterial())
            {
                return;
            }

            DrawWireCircle(worldPose, radius, thickness, color1);
            DrawWireCircle(new Pose(worldPose.position, Quaternion.LookRotation(worldPose.right, worldPose.up)),
                radius, thickness, color2);
            DrawWireCircle(new Pose(worldPose.position, Quaternion.LookRotation(worldPose.up, worldPose.forward)),
                radius, thickness, color3);
        }

        /// <summary>
        /// Queues the swept volume of a spherecast, as a wireframe capsule.
        /// </summary>
        public void DrawWireSpherecast(Vector3 worldPosition1, Vector3 worldPosition2, float worldRadius,
            float thickness, Color color)
        {
            if (!EnsureMaterial())
            {
                return;
            }

            Vector3 toPosition2 = worldPosition2 - worldPosition1;
            float distance = toPosition2.magnitude;
            Quaternion rotation = distance > 0f ? Quaternion.LookRotation(toPosition2 / distance) : Quaternion.identity;

            DrawWireSphere(new Pose(worldPosition1, rotation), worldRadius, thickness, color);
            if (distance <= 0f)
            {
                return;
            }

            DrawLine(worldPosition1 + worldRadius * Vector3.up, worldPosition2 + worldRadius * Vector3.up, thickness, color);
            DrawLine(worldPosition1 + worldRadius * Vector3.down, worldPosition2 + worldRadius * Vector3.down, thickness, color);
            DrawLine(worldPosition1 + worldRadius * Vector3.right, worldPosition2 + worldRadius * Vector3.right, thickness, color);
            DrawLine(worldPosition1 + worldRadius * Vector3.left, worldPosition2 + worldRadius * Vector3.left, thickness, color);
            DrawLine(worldPosition1 + worldRadius * Vector3.forward, worldPosition2 + worldRadius * Vector3.forward, thickness, color);
            DrawLine(worldPosition1 + worldRadius * Vector3.back, worldPosition2 + worldRadius * Vector3.back, thickness, color);
            DrawWireSphere(new Pose(worldPosition2, rotation), worldRadius, thickness, color);
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            _cubeMesh = CreatePrimitiveMesh(PrimitiveType.Cube);
            _sphereMesh = CreatePrimitiveMesh(PrimitiveType.Sphere);
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                _lines.Clear();
                _spheres.Clear();
            }
        }

        // Late, so poses settled by physics and tracking during the frame are what get drawn.
        protected virtual void LateUpdate()
        {
            DrawQueuedLines();
            DrawQueuedSpheres();
        }

        private bool EnsureMaterial()
        {
            if (_material != null)
            {
                return true;
            }

            if (!_materialWarningLogged)
            {
                Debug.LogWarning($"[{nameof(DebugDraw)}] No material assigned. Add a {nameof(DebugDraw)} to the " +
                    $"scene with a material using the \"{ShaderName}\" shader and GPU instancing enabled.");
                _materialWarningLogged = true;
            }

            return false;
        }

        private void DrawQueuedLines()
        {
            if (_material == null || _lines.Count == 0)
            {
                return;
            }

            int count = _lines.Count;
            EnsureCapacity(ref _lineMatrices, ref _lineColors, ref _linePropertyBlock, count);

            for (int i = 0; i < count; ++i)
            {
                (Vector3 start, Vector3 end, float thickness, Color color) = _lines[i];

                float length = Vector3.Distance(start, end);
                Vector3 direction = length > MinimumLineLength ? (end - start) / length : Vector3.forward;
                float halfThickness = thickness / 2f;

                _lineMatrices[i] = Matrix4x4.TRS(
                    (start + end) / 2f,
                    Quaternion.LookRotation(direction),
                    new Vector3(halfThickness, halfThickness, Mathf.Max(MinimumRenderedLineLength, length)));
                _lineColors[i] = color;
            }

            _linePropertyBlock.SetVectorArray(BaseColorProperty, _lineColors);
            Graphics.DrawMeshInstanced(_cubeMesh, 0, _material, _lineMatrices, count, _linePropertyBlock);
            _lines.Clear();
        }

        private void DrawQueuedSpheres()
        {
            if (_material == null || _spheres.Count == 0)
            {
                return;
            }

            int count = _spheres.Count;
            EnsureCapacity(ref _sphereMatrices, ref _sphereColors, ref _spherePropertyBlock, count);

            for (int i = 0; i < count; ++i)
            {
                (Vector3 position, float radius, Color color) = _spheres[i];

                // The primitive sphere has a baked radius of 0.5, hence the doubling.
                Vector3 scale = Vector3.one * Mathf.Max(MinimumRenderedSphereRadius, radius) * 2f;
                _sphereMatrices[i] = Matrix4x4.TRS(position, Quaternion.identity, scale);
                _sphereColors[i] = color;
            }

            _spherePropertyBlock.SetVectorArray(BaseColorProperty, _sphereColors);
            Graphics.DrawMeshInstanced(_sphereMesh, 0, _material, _sphereMatrices, count, _spherePropertyBlock);
            _spheres.Clear();
        }

        /// <summary>
        /// Sizes the instancing buffers to exactly <paramref name="count"/>.
        /// </summary>
        /// <remarks>
        /// Exactly, not at least: <see cref="MaterialPropertyBlock.SetVectorArray(string, Vector4[])"/>
        /// pushes the whole array, and an oversized one disagrees with the instance count
        /// <see cref="Graphics.DrawMeshInstanced(Mesh, int, Material, Matrix4x4[], int, MaterialPropertyBlock)"/>
        /// is given, which silently stops the batch rendering. Do not grow these geometrically.
        /// </remarks>
        private static void EnsureCapacity(ref Matrix4x4[] matrices, ref Vector4[] colors,
            ref MaterialPropertyBlock propertyBlock, int count)
        {
            if (matrices == null || matrices.Length != count)
            {
                matrices = new Matrix4x4[count];
            }

            if (colors == null || colors.Length != count)
            {
                colors = new Vector4[count];
                propertyBlock = new MaterialPropertyBlock();
            }
        }

        private static Mesh CreatePrimitiveMesh(PrimitiveType type)
        {
            GameObject primitive = GameObject.CreatePrimitive(type);
            Mesh mesh = primitive.GetComponent<MeshFilter>().sharedMesh;
            DestroyImmediate(primitive);
            return mesh;
        }

        #region Inject

        public void InjectOptionalMaterial(Material material)
        {
            _material = material;
        }

        #endregion
    }
}

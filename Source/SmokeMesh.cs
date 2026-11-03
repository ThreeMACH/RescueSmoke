using UnityEngine;

namespace RescueSmoke
{
    /// <summary>
    /// 程序化单位立方体 mesh（8 顶点 / 36 索引）。所有烟源共享同一个静态缓存，
    /// 实际盒尺寸由烟源 GameObject 的 transform.localScale 设置。
    /// </summary>
    public static class SmokeMesh
    {
        private static Mesh _mesh;

        /// <summary>取得共享的单位立方体 mesh；首次调用时创建。</summary>
        public static Mesh Get()
        {
            if (_mesh == null)
            {
                _mesh = Create();
            }

            return _mesh;
        }

        private static Mesh Create()
        {
            Mesh mesh = new Mesh();
            mesh.name = "RescueSmokeCube";

            // 顶点顺序：0-3 为 z=-0.5 面（左下、右下、右上、左上），4-7 为 z=+0.5 面。
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, -0.5f), // 0
                new Vector3(0.5f, -0.5f, -0.5f),  // 1
                new Vector3(0.5f, 0.5f, -0.5f),   // 2
                new Vector3(-0.5f, 0.5f, -0.5f),  // 3
                new Vector3(-0.5f, -0.5f, 0.5f),  // 4
                new Vector3(0.5f, -0.5f, 0.5f),   // 5
                new Vector3(0.5f, 0.5f, 0.5f),    // 6
                new Vector3(-0.5f, 0.5f, 0.5f)    // 7
            };

            // Unity 正面绕序为「从盒外看顺时针」，这样 RecalculateNormals 得到朝外的法线。
            mesh.triangles = new[]
            {
                4, 5, 6, 4, 6, 7, // +Z
                1, 0, 3, 1, 3, 2, // -Z
                1, 2, 6, 1, 6, 5, // +X
                0, 4, 7, 0, 7, 3, // -X
                3, 7, 6, 3, 6, 2, // +Y
                0, 1, 5, 0, 5, 4  // -Y
            };

            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            // 运行时创建、由静态字段缓存：不随场景保存，也不被 Resources.UnloadUnusedAssets 回收。
            mesh.hideFlags = HideFlags.DontSave;
            return mesh;
        }
    }
}

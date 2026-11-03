using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    /// <summary>
    /// 从 GameData/RescueSmoke/PluginData 下的预编译 AssetBundle 里加载
    /// <c>RescueSmoke/Volume</c> shader（按当前图形 API 选 bundle 变体）。
    /// 加载成功后静态缓存；失败返回 null（下次调用重试），调用方回退到内置占位材质。
    /// 只在 Unity 主线程调用（Awake / Init），不涉及并发。
    /// </summary>
    public static class SmokeShaderLoader
    {
        /// <summary>bundle 内的 shader 名（对应 <c>Shader "RescueSmoke/Volume"</c>）。</summary>
        public const string ShaderName = "RescueSmoke/Volume";

        private const string BundleDirectory = "GameData/RescueSmoke/PluginData/";
        private const string D3D11BundleFile = "rescue-smoke-d3d11.bundle";
        private const string OpenGLBundleFile = "rescue-smoke-opengl.bundle";

        private static Shader _shader;

        /// <summary>shader 是否已成功加载（未加载时为 false，下次 <see cref="Load"/> 会重试）。</summary>
        public static bool Available
        {
            get { return _shader != null; }
        }

        /// <summary>
        /// 加载并缓存 shader。失败时 LogError 并返回 null，不抛异常
        /// （触发链路必须继续走占位回退）。
        /// </summary>
        public static Shader Load()
        {
            if (_shader != null)
            {
                return _shader;
            }

            AssetBundle bundle = null;
            string path = null;
            try
            {
                path = ResolveBundlePath();
                if (!File.Exists(path))
                {
                    Fail("file not found: " + path);
                    return null;
                }

                bundle = AssetBundle.LoadFromFile(path);
                if (bundle == null)
                {
                    Fail("AssetBundle.LoadFromFile returned null: " + path);
                    return null;
                }

                Shader shader = bundle.LoadAsset<Shader>(ShaderName);
                if (shader == null)
                {
                    // Unity 2019 的 bundle 资产名可能带 Assets/... 前缀或小写路径，
                    // 按名取不到时退化为遍历所有资产找第一个 Shader。
                    shader = FindShader(bundle);
                }

                if (shader == null)
                {
                    Fail("no Shader asset in bundle: " + path);
                    return null;
                }

                _shader = shader;

                // 成功后故意不 Unload：shader 资产属于该 bundle，卸载会让材质失效。
                bundle = null;
                return _shader;
            }
            catch (Exception e)
            {
                Fail("exception loading " + (path ?? "<unresolved path>") + ": " + e);
                return null;
            }
            finally
            {
                if (bundle != null)
                {
                    bundle.Unload(false);
                }
            }
        }

        /// <summary>
        /// 按图形 API 选 bundle：OpenGLCore 用 opengl 变体，其余（含 D3D11）用 d3d11 变体。
        /// 路径拼接与 KSP 一致：<c>KSPUtil.ApplicationRootPath</c> 已带结尾分隔符。
        /// </summary>
        private static string ResolveBundlePath()
        {
            string file = SystemInfo.graphicsDeviceType == GraphicsDeviceType.OpenGLCore
                ? OpenGLBundleFile
                : D3D11BundleFile;

            return KSPUtil.ApplicationRootPath + BundleDirectory + file;
        }

        /// <summary>按名取不到时遍历 bundle 里的资产，返回第一个 Shader。</summary>
        private static Shader FindShader(AssetBundle bundle)
        {
            string[] names = bundle.GetAllAssetNames();
            if (names == null)
            {
                return null;
            }

            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    Shader shader = bundle.LoadAsset<Shader>(names[i]);
                    if (shader != null)
                    {
                        return shader;
                    }
                }
                catch (Exception)
                {
                    // 部分 Unity 版本对非 Shader 资产会抛异常；继续找下一个。
                }
            }

            return null;
        }

        private static void Fail(string message)
        {
            Debug.LogError("[RescueSmoke] shader bundle failed: " + message);
        }
    }
}

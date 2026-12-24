using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace RescueSmoke
{
    public sealed class V5Config
    {
        public bool enabled = true;
        public bool showHud = false;
        public bool autoActivateOnWater = true;
        public bool groundShadowEnabled = true;

        public float renderScale = 0.5f;
        public int maxSteps = 36;
        public float volumeFadeStartM = 2000f;
        public float volumeFadeEndM = 3000f;

        public float densityMultiplier = 2.85f;
        public float radiusScale = 1.0f;
        public float plumeLifeSeconds = 13.5f;
        public float billowStrength = 0.92f;
        public float noiseScale = 1.05f;
        public float detailScale = 2.15f;
        public float shadowStrength = 1.65f;
        public float powderStrength = 0.65f;
        public float forwardScatter = 0.52f;
        public float ambientFloor = 0.38f;

        // Bright vivid international distress signal orange
        public Color smokeColorLit = new Color(1.00f, 0.62f, 0.06f, 1f);
        public Color smokeColorCore = new Color(1.00f, 0.46f, 0.03f, 1f);
        public Color smokeColorShadow = new Color(0.90f, 0.30f, 0.02f, 1f);

        public float windScale = 0.65f;
        public float windMaxSpeed = 28.0f;
        public float windSmoothTau = 0.8f;
    }

    public static class V5Cfg
    {
        public static V5Config Current = new V5Config();

        public static string PluginDataDir
        {
            get
            {
                string root = KSPUtil.ApplicationRootPath;
                if (!root.EndsWith("/") && !root.EndsWith("\\")) root += "/";
                return root + "GameData/RescueSmoke/PluginData/";
            }
        }

        public static string CfgPath { get { return PluginDataDir + "V5Volumetric.cfg"; } }

        public static void Load()
        {
            V5Config c = new V5Config();
            try
            {
                if (File.Exists(CfgPath))
                {
                    ConfigNode fileNode = ConfigNode.Load(CfgPath);
                    ConfigNode root = fileNode != null ? (fileNode.GetNode("V5_VOLUMETRIC") ?? fileNode) : null;
                    if (root != null)
                    {
                        c.enabled = ReadBool(root, "enabled", c.enabled);
                        c.showHud = ReadBool(root, "showHud", c.showHud);
                        c.autoActivateOnWater = ReadBool(root, "autoActivateOnWater", c.autoActivateOnWater);
                        c.groundShadowEnabled = ReadBool(root, "groundShadowEnabled", c.groundShadowEnabled);

                        c.renderScale = Mathf.Clamp(ReadFloat(root, "renderScale", c.renderScale), 0.25f, 1.0f);
                        c.maxSteps = Mathf.Clamp(ReadInt(root, "maxSteps", c.maxSteps), 12, 56);
                        c.volumeFadeStartM = Mathf.Clamp(ReadFloat(root, "volumeFadeStartM", c.volumeFadeStartM), 200f, 10000f);
                        c.volumeFadeEndM = Mathf.Clamp(ReadFloat(root, "volumeFadeEndM", c.volumeFadeEndM), c.volumeFadeStartM + 100f, 15000f);

                        c.densityMultiplier = Mathf.Clamp(ReadFloat(root, "densityMultiplier", c.densityMultiplier), 0.2f, 10.0f);
                        c.radiusScale = Mathf.Clamp(ReadFloat(root, "radiusScale", c.radiusScale), 0.3f, 2.5f);
                        c.plumeLifeSeconds = Mathf.Clamp(ReadFloat(root, "plumeLifeSeconds", c.plumeLifeSeconds), 6.0f, 25.0f);
                        c.billowStrength = Mathf.Clamp(ReadFloat(root, "billowStrength", c.billowStrength), 0.0f, 1.5f);
                        c.noiseScale = Mathf.Clamp(ReadFloat(root, "noiseScale", c.noiseScale), 0.05f, 3.0f);
                        c.detailScale = Mathf.Clamp(ReadFloat(root, "detailScale", c.detailScale), 1.0f, 5.0f);
                        c.shadowStrength = Mathf.Clamp(ReadFloat(root, "shadowStrength", c.shadowStrength), 0.0f, 5.0f);
                        c.powderStrength = Mathf.Clamp(ReadFloat(root, "powderStrength", c.powderStrength), 0.0f, 1.0f);
                        c.forwardScatter = Mathf.Clamp(ReadFloat(root, "forwardScatter", c.forwardScatter), 0.0f, 0.9f);
                        c.ambientFloor = Mathf.Clamp(ReadFloat(root, "ambientFloor", c.ambientFloor), 0.05f, 1.0f);

                        c.smokeColorLit = ReadColor(root, "smokeColorLit", c.smokeColorLit);
                        c.smokeColorCore = ReadColor(root, "smokeColorCore", c.smokeColorCore);
                        c.smokeColorShadow = ReadColor(root, "smokeColorShadow", c.smokeColorShadow);

                        c.windScale = Mathf.Clamp(ReadFloat(root, "windScale", c.windScale), 0.0f, 3.0f);
                        c.windMaxSpeed = Mathf.Clamp(ReadFloat(root, "windMaxSpeed", c.windMaxSpeed), 0.0f, 250.0f);
                        c.windSmoothTau = Mathf.Clamp(ReadFloat(root, "windSmoothTau", c.windSmoothTau), 0.05f, 10.0f);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[RescueSmoke][V5] V5Volumetric.cfg parse error: " + e.Message);
            }

            Current = c;
            ApplyUserParams();
        }

        public static void ApplyUserParams()
        {
            RescueSmokeParams.ApplyToV5(Current);
        }

        private static bool ReadBool(ConfigNode n, string key, bool dflt)
        {
            string v = n.GetValue(key);
            if (string.IsNullOrEmpty(v)) return dflt;
            v = v.Trim().ToLowerInvariant();
            if (v == "1" || v == "true" || v == "on" || v == "yes") return true;
            if (v == "0" || v == "false" || v == "off" || v == "no") return false;
            return dflt;
        }

        private static float ReadFloat(ConfigNode n, string key, float dflt)
        {
            string v = n.GetValue(key);
            float f;
            if (!string.IsNullOrEmpty(v) && float.TryParse(v.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f))
                return f;
            return dflt;
        }

        private static int ReadInt(ConfigNode n, string key, int dflt)
        {
            string v = n.GetValue(key);
            int i;
            if (!string.IsNullOrEmpty(v) && int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out i))
                return i;
            return dflt;
        }

        private static Color ReadColor(ConfigNode n, string key, Color dflt)
        {
            string v = n.GetValue(key);
            if (string.IsNullOrEmpty(v)) return dflt;
            string[] parts = v.Split(',');
            if (parts.Length < 3) return dflt;
            float r, g, b;
            if (float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r) &&
                float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out g) &&
                float.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out b))
            {
                return new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), 1f);
            }
            return dflt;
        }
    }
}

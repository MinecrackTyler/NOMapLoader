using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.SceneLoading;
using Unity.Loading;
using UnityEngine;

namespace NOMapLoader;

public class CustomMapData
{
    public MapDetails Details;
    public MapSettings Settings;
    public GameObject Prefab;
}

[BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
[BepInDependency("com.nikkorap.blueprinter", BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BaseUnityPlugin
{
    internal static new ManualLogSource Logger;
    internal static Dictionary<string, CustomMapData> CustomMaps = new Dictionary<string, CustomMapData>();
    internal static string[] PreloadedMaps = ["Terrain_naval", "Terrain1"];
    internal static bool BlueprinterLoaded;
    
    [Conditional("DEBUG")]
    internal static void DebugLog(string msg)
    {
        Logger.LogInfo(msg);
    }
    
    private async void Awake()
    {
        Logger = base.Logger;
        base.Logger.LogInfo($"Plugin {PluginInfo.PLUGIN_GUID} is loaded!");
        if (Chainloader.PluginInfos.ContainsKey("com.nikkorap.blueprinter"))
        {
            BlueprinterHelper.Initialize();
            Logger.LogInfo("Blueprinter detected, scanning for external bundles!");
            BlueprinterLoaded = true;
        }
        else
        {
            BlueprinterLoaded = false;
        }
        Harmony harmony = new Harmony(PluginInfo.PLUGIN_GUID);
        BlueprinterHelper.Initialize();
        harmony.PatchAll();
        
        await BuildMapTable();

        if (BlueprinterLoaded)
        {
            MapLoader mapLoader = Resources.Load<MapLoader>("MapLoader");
            if (mapLoader == null)
            {
                Plugin.Logger.LogError("No MapLoader found");
                return;
            }
            foreach (var mapName in CustomMaps.Keys)
            {
                CustomMapData customMapData = Plugin.CustomMaps[mapName];
                mapLoader.Maps = mapLoader.Maps.AddToArray(customMapData.Details);
            }
            Logger.LogInfo($"Injected {CustomMaps.Count} custom maps into MapLoader");
        }
    }

    private async Task BuildMapTable()
    {
        string pluginDir = Path.GetDirectoryName(Info.Location);

        if (pluginDir == null)
        {
            Logger.LogError("Plugin Directory is null!");
            return;
        }
        
        var mapBundles = Directory.GetFiles(pluginDir, "*")
            .Where(f => f.Contains("map_")).ToList();
        
        Logger.LogInfo("Detected local Bundles:");
        foreach (string s in mapBundles)
        {
            Logger.LogInfo(Path.GetFileName(s));
        }

        var excludeBundles = new List<string>();
        if (BlueprinterLoaded)
        {
            while (!BlueprinterHelper.PatchingComplete)
            {
                await Task.Yield();
            }
            excludeBundles = mapBundles.Where(f => Path.GetExtension(f).Contains("nobp")).ToList();
        }
        
        var externalBundles = AssetBundle.GetAllLoadedAssetBundles().ToList();
        var localBundles = mapBundles.Except(excludeBundles).ToList();
        
        Logger.LogInfo($"Found {localBundles.Count + externalBundles.Count} map bundles");
        Logger.LogInfo($"Details: {externalBundles.Count} external bundles");
        Logger.LogInfo($"Details: {localBundles.Count} local bundles");
        
        foreach (var bundleFile in localBundles)
        {
            var fileName = Path.GetFileName(bundleFile);
            Logger.LogInfo($"Attempting to load map bundle: {fileName}");
            
            AssetBundle bundle = AssetBundle.LoadFromFile(bundleFile);
            if (bundle == null)
            {
                Logger.LogError($"Failed to load map bundle: {fileName}");
                continue;
            }
            
            var mapDetails = bundle.LoadAllAssets<MapDetails>().ToList();

            foreach (var mapDetail in mapDetails)
            {
                GameObject mapPrefab = bundle.LoadAsset<GameObject>(mapDetail.PrefabName);

                if (mapPrefab == null)
                {
                    Logger.LogError($"Failed to load map prefab: {mapDetail.PrefabName}");
                    continue;
                }
                MapSettings settings = mapPrefab.GetComponent<MapSettings>();
                if (settings == null)
                {
                    Logger.LogError($"Failed to load map settings: {mapDetail.PrefabName}");
                    continue;
                }
                
                CustomMapData mapData = new CustomMapData
                {
                    Details = mapDetail,
                    Settings = settings,
                    Prefab = mapPrefab
                };
                
                CustomMaps[mapDetail.PrefabName] = mapData;
            }
            //bundle.Unload(false);
        }
        
        
        foreach (var bundle in externalBundles)
        {
            var fileName = bundle.name;
            Logger.LogInfo($"Attempting to load map bundle: {fileName}");
            
            if (bundle == null)
            {
                Logger.LogError($"Failed to load map bundle: {fileName}");
                continue;
            }
            
            var mapDetails = bundle.LoadAllAssets<MapDetails>().ToList();

            foreach (var mapDetail in mapDetails)
            {
                GameObject mapPrefab = bundle.LoadAsset<GameObject>(mapDetail.PrefabName);

                if (mapPrefab == null)
                {
                    Logger.LogError($"Failed to load map prefab: {mapDetail.PrefabName}");
                    continue;
                }
                MapSettings settings = mapPrefab.GetComponent<MapSettings>();
                if (settings == null)
                {
                    Logger.LogError($"Failed to load map settings: {mapDetail.PrefabName}");
                    continue;
                }
                
                CustomMapData mapData = new CustomMapData
                {
                    Details = mapDetail,
                    Settings = settings,
                    Prefab = mapPrefab
                };
                
                CustomMaps[mapDetail.PrefabName] = mapData;
            }
            //bundle.Unload(false);
        }
        
        foreach (var detail in Resources.FindObjectsOfTypeAll<MapDetails>()) //if anything is missed or loaded some other method somehow
        {
            if (detail.PrefabName?.StartsWith("cm.", System.StringComparison.Ordinal) == true || PreloadedMaps.Contains(detail.PrefabName)) continue;
            var mapPrefab = Resources.FindObjectsOfTypeAll<GameObject>().FirstOrDefault(x => x.name == detail.PrefabName);
            
            if (mapPrefab == null)
            {
                Logger.LogError($"Failed to load map prefab: {detail.PrefabName}");
                continue;
            }
            MapSettings settings = mapPrefab.GetComponent<MapSettings>();
            if (settings == null)
            {
                Logger.LogError($"Failed to load map settings: {detail.PrefabName}");
                continue;
            }
            
            CustomMapData mapData = new CustomMapData
            {
                Details = detail,
                Settings = settings,
                Prefab = mapPrefab
            };
                
            CustomMaps[detail.PrefabName] = mapData;
        }
    }
}

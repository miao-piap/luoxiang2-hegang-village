using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for the refined anime models (Assets/Models3D/Meshes/*.obj).
/// Per unity-import-3d-models / unity-animation skills: meter scale, imported
/// smooth normals, calculated tangents, no material search (toon materials are
/// assigned by AnimeModelFactory), LOD-ready naming.
/// Run: menu Luo2 > Apply Model Import Settings.
/// </summary>
public static class ModelImportSetup
{
    [MenuItem("Luo2/Apply Model Import Settings")]
    public static void Apply()
    {
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/Models3D/Meshes" });
        int changed = 0;
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) continue;
            importer.globalScale = 1f;                 // models authored in meters
            importer.useFileScale = false;
            importer.importNormals = ModelImporterNormals.Import;   // smooth vertex normals
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.importAnimation = false;          // procedural rig drives motion
            importer.animationType = ModelImporterAnimationType.None;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.optimizeMeshPolygons = true;
            importer.optimizeMeshVertices = true;
            importer.meshCompression = ModelImporterMeshCompression.Medium;
            importer.isReadable = false;
            importer.SaveAndReimport();
            changed++;
        }
        Debug.Log($"[Luo2] Model import settings applied to {changed} meshes.");
    }
}

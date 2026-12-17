using UnityEditor;
using UnityEngine;

/// <summary>
/// Memastikan material lintas-FBX pada FEB_Terminal_Jembatan otomatis ter-relink
/// setelah clone proyek baru agar dinding gedung tidak tampil pink (null material).
/// </summary>
[InitializeOnLoad]
public static class AutoFixFebTerminalMaterial
{
    private const string TerminalFbxPath = "Assets/aset/FISIPB_JembatanFEB/FEB_Terminal_Jembatan.fbx";
    private const string GedungFebFbxPath = "Assets/aset/Gedung FEB.fbx";
    private const string SessionKey = "AutoFixFebTerminalMaterial_Attempted";

    static AutoFixFebTerminalMaterial()
    {
        EditorApplication.delayCall += EnsureMaterialsLinked;
    }

    [MenuItem("Tools/Fix Pink FEB Material")]
    public static void FixNow()
    {
        SessionState.SetBool(SessionKey, false);
        EnsureMaterialsLinked();
    }

    private static void EnsureMaterialsLinked()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            return;

        GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TerminalFbxPath);
        if (fbxPrefab == null || !HasNullMaterial(fbxPrefab))
            return;

        if (SessionState.GetBool(SessionKey, false))
            return;
        SessionState.SetBool(SessionKey, true);

        if (AssetDatabase.LoadAssetAtPath<GameObject>(GedungFebFbxPath) == null)
            AssetDatabase.ImportAsset(GedungFebFbxPath, ImportAssetOptions.ForceSynchronousImport);

        AssetDatabase.ImportAsset(TerminalFbxPath, ImportAssetOptions.ForceUpdate);
    }

    private static bool HasNullMaterial(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Material[] mats = renderers[i].sharedMaterials;
            for (int j = 0; j < mats.Length; j++)
            {
                if (mats[j] == null)
                    return true;
            }
        }
        return false;
    }
}

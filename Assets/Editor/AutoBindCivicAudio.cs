using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Memasang komponen CivicVtecEngineAudio dan mengonfigurasi klip audio B16A VTEC ke Mobil_Merah secara otomatis.
/// </summary>
[InitializeOnLoad]
public static class AutoBindCivicAudio
{
    private const string AudioDir = "Assets/Audio/CivicSiEF";
    private static readonly string[] LoopFiles =
    {
        "Civic Idle.wav",
        "Civic Low.wav",
        "Civic Cruise.wav",
        "Civic Mid.wav",
        "Civic VTEC High.wav",
        "Civic VTEC Redline.wav"
    };

    static AutoBindCivicAudio()
    {
        EditorApplication.delayCall += TryBindOnce;
    }

    private static void TryBindOnce()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        EnsurePcmImport(AudioDir + "/Civic Ignition.wav");
        foreach (string file in LoopFiles)
            EnsurePcmImport(AudioDir + "/" + file);

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
            return;

        GameObject mobil = GameObject.Find("Mobil_Merah");
        if (mobil == null || mobil.GetComponent<UniversalCarDriveController>() == null)
            return;

        CivicVtecEngineAudio audioComp = mobil.GetComponent<CivicVtecEngineAudio>();
        if (audioComp == null)
            audioComp = Undo.AddComponent<CivicVtecEngineAudio>(mobil);

        var so = new SerializedObject(audioComp);
        SerializedProperty ignProp = so.FindProperty("ignition");
        SerializedProperty loopsProp = so.FindProperty("engineLoops");
        if (ignProp == null || loopsProp == null)
            return;

        bool changed = false;
        if (ignProp.objectReferenceValue == null)
        {
            AudioClip ignClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/Civic Ignition.wav");
            if (ignClip != null)
            {
                ignProp.objectReferenceValue = ignClip;
                changed = true;
            }
        }

        if (loopsProp.arraySize != LoopFiles.Length)
        {
            loopsProp.arraySize = LoopFiles.Length;
            changed = true;
        }

        for (int i = 0; i < LoopFiles.Length; i++)
        {
            SerializedProperty elem = loopsProp.GetArrayElementAtIndex(i);
            if (elem.objectReferenceValue == null)
            {
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/" + LoopFiles[i]);
                if (clip != null)
                {
                    elem.objectReferenceValue = clip;
                    changed = true;
                }
            }
        }

        if (changed)
        {
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(audioComp);
            EditorSceneManager.MarkSceneDirty(scene);
        }
    }

    private static void EnsurePcmImport(string assetPath)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
        if (importer == null)
            return;

        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        if (settings.compressionFormat == AudioCompressionFormat.PCM &&
            settings.loadType == AudioClipLoadType.DecompressOnLoad)
            return;

        settings.compressionFormat = AudioCompressionFormat.PCM;
        settings.loadType = AudioClipLoadType.DecompressOnLoad;
        importer.defaultSampleSettings = settings;
        importer.forceToMono = true;
        importer.SaveAndReimport();
    }
}

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Memasang komponen FerrariEngineAudio dan mengonfigurasi klip audio Ferrari 458 secara otomatis.
/// </summary>
[InitializeOnLoad]
public static class AutoBindFerrariAudio
{
    private const string AudioDir = "Assets/Audio/Ferrari458";
    private static readonly string[] LoopFiles =
    {
        "458 Idle.wav",
        "458 Low.wav",
        "458 Pull.wav",
        "458 Mid.wav",
        "458 High.wav",
        "458 Redline.wav"
    };

    static AutoBindFerrariAudio()
    {
        EditorApplication.delayCall += TryBindOnce;
    }

    private static void TryBindOnce()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        EnsurePcmImport(AudioDir + "/458 Ignition.wav");
        foreach (string file in LoopFiles)
            EnsurePcmImport(AudioDir + "/" + file);

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
            return;

        GameObject ferrari = GameObject.Find("Ferrari_458_Speciale");
        FerrariDriveController driver = ferrari != null
            ? ferrari.GetComponent<FerrariDriveController>()
            : Object.FindFirstObjectByType<FerrariDriveController>();

        if (driver == null)
            return;

        ferrari = driver.gameObject;

        FerrariEngineAudio audioComp = ferrari.GetComponent<FerrariEngineAudio>();
        if (audioComp == null)
            audioComp = Undo.AddComponent<FerrariEngineAudio>(ferrari);

        var so = new SerializedObject(audioComp);
        SerializedProperty ignProp = so.FindProperty("ignition");
        SerializedProperty loopsProp = so.FindProperty("engineLoops");
        if (ignProp == null || loopsProp == null)
            return;

        bool changed = false;
        if (ignProp.objectReferenceValue == null)
        {
            AudioClip ignClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/458 Ignition.wav");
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

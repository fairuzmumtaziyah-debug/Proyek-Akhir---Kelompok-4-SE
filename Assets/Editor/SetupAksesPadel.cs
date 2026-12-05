using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class SetupAksesPadel
{
    private const string RootName = "Jalan_Akses_Sense_Padel";
    private const float DrivewayWidth = 6.0f;

    static SetupAksesPadel()
    {
        EditorApplication.delayCall += TryAutoBuildOnce;
    }

    private static void TryAutoBuildOnce()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        if (GameObject.Find(RootName) != null)
            return;

        BuildAccessRoad();
    }

    [MenuItem("Jelajah Kampus/Pasang Jalan Akses Sense Padel")]
    public static void BuildAccessRoad()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
            return;

        GameObject old = GameObject.Find(RootName);
        if (old != null)
            Object.DestroyImmediate(old);

        GameObject sensePadel = FindSensePadelRoot(scene);
        GameObject trotoar = GameObject.Find("Trotoar_Kampus_Barat_L");
        GameObject kanstin = GameObject.Find("Kanstin_Trotoar_Barat_L");
        GameObject aspalUtama = GameObject.Find("Aspal_Jalan_Selatan_Utama");

        if (sensePadel == null || trotoar == null || aspalUtama == null)
        {
            Debug.LogWarning("[SetupAksesPadel] Objek acuan belum lengkap di scene aktif.");
            return;
        }

        Bounds trotoarBounds = GetObjectBounds(trotoar);
        Bounds aspalBounds = GetObjectBounds(aspalUtama);

        float roadTopY = aspalBounds.max.y;
        float trotoarTopY = trotoarBounds.max.y;
        float trotoarFrontZ = trotoarBounds.max.z;
        float trotoarBackZ = trotoarBounds.min.z;

        // Cari posisi tengah bukaan dari dua cone oranye Sense_Padel
        float centerX = ResolveEntranceCenterX(sensePadel);
        float padelFloorTopY = trotoarTopY - 0.04f;
        float padelConnectZ = trotoarBackZ - 1.8f;

        ResolvePadelFloorEdge(sensePadel, centerX, trotoarBackZ, ref padelFloorTopY, ref padelConnectZ);

        // Pastikan lantai courtyard Sense_Padel punya collider agar mobil tidak tembus
        EnsurePadelFloorColliders(sensePadel);

        // Belah Kanstin_Trotoar_Barat_L kiri-kanan supaya tidak mengganjal jalan akses
        if (kanstin != null)
            SplitCurbForDriveway(kanstin, centerX, DrivewayWidth);

        Material aspalMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/JalanSelatan/JS_Aspal.mat");
        Material kanstinMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/JalanSelatan/JS_KanstinHP.mat");

        Transform parent = trotoar.transform.parent != null ? trotoar.transform.parent : null;
        GameObject root = new GameObject(RootName);
        if (parent != null)
            root.transform.SetParent(parent, true);

        float surfaceY = trotoarTopY + 0.01f;
        float slabThickness = 0.14f;

        // 1. Apron aspal rata di atas area trotoar
        float trotoarDepth = Mathf.Max(1.0f, trotoarFrontZ - trotoarBackZ);
        CreateAsphaltSegment(
            root.transform,
            "Apron_Aspal_Trotoar",
            new Vector3(centerX, surfaceY - slabThickness * 0.5f, (trotoarFrontZ + trotoarBackZ) * 0.5f),
            Quaternion.identity,
            new Vector3(DrivewayWidth, slabThickness, trotoarDepth),
            aspalMat);

        // 2. Tanjakan halus dari Aspal_Jalan_Selatan_Utama ke Apron_Aspal_Trotoar
        float rampFrontZ = trotoarFrontZ + 1.55f;
        CreateRampBetween(
            root.transform,
            "Tanjakan_Jalan_Raya",
            centerX,
            DrivewayWidth,
            slabThickness,
            rampFrontZ,
            roadTopY,
            trotoarFrontZ,
            surfaceY,
            aspalMat);

        // 3. Jembatan aspal melintasi strip hijau menuju pelataran Sense_Padel
        float padelTargetY = Mathf.Max(roadTopY + 0.02f, padelFloorTopY + 0.008f);
        float bridgeEndZ = Mathf.Min(trotoarBackZ - 0.5f, padelConnectZ);
        CreateRampBetween(
            root.transform,
            "Jembatan_Rumput_Padel",
            centerX,
            DrivewayWidth,
            slabThickness,
            trotoarBackZ,
            surfaceY,
            bridgeEndZ,
            padelTargetY,
            aspalMat);

        // 4. Kanstin tepi kiri & kanan sepanjang jembatan + apron
        float curbLength = Mathf.Max(2.0f, trotoarFrontZ - bridgeEndZ);
        float curbCenterZ = (trotoarFrontZ + bridgeEndZ) * 0.5f;
        float curbY = Mathf.Max(surfaceY, padelTargetY) + 0.04f;
        CreateCurbBorder(root.transform, "Kanstin_Akses_Kiri", new Vector3(centerX - DrivewayWidth * 0.5f - 0.09f, curbY, curbCenterZ), curbLength, kanstinMat);
        CreateCurbBorder(root.transform, "Kanstin_Akses_Kanan", new Vector3(centerX + DrivewayWidth * 0.5f + 0.09f, curbY, curbCenterZ), curbLength, kanstinMat);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log($"[SetupAksesPadel] Jalan akses berhasil dipasang di X={centerX:F2}, lebar={DrivewayWidth:F1}m, " +
                  $"Z={bridgeEndZ:F2}..{rampFrontZ:F2}, roadY={roadTopY:F2} -> apronY={surfaceY:F2} -> padelY={padelTargetY:F2}");
    }

    private static GameObject FindSensePadelRoot(Scene scene)
    {
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name.Contains("Sense_Padel"))
                return go;
        }
        return null;
    }

    private static float ResolveEntranceCenterX(GameObject sensePadel)
    {
        var coneXs = new List<float>();
        foreach (Renderer r in sensePadel.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material m in r.sharedMaterials)
            {
                if (m != null && m.name.Contains("Mat_ConeOrange"))
                {
                    coneXs.Add(r.bounds.center.x);
                    break;
                }
            }
        }

        if (coneXs.Count >= 2)
        {
            float sum = 0f;
            for (int i = 0; i < coneXs.Count; i++)
                sum += coneXs[i];
            return sum / coneXs.Count;
        }

        return -308.07f;
    }

    private static void ResolvePadelFloorEdge(GameObject sensePadel, float centerX, float trotoarBackZ, ref float floorTopY, ref float connectZ)
    {
        float bestDist = float.MaxValue;
        foreach (Renderer r in sensePadel.GetComponentsInChildren<Renderer>(true))
        {
            Bounds b = r.bounds;
            if (b.size.x < 3f || b.size.z < 3f || b.size.y > 0.8f)
                continue;
            if (centerX < b.min.x - 1f || centerX > b.max.x + 1f)
                continue;
            if (b.max.z > trotoarBackZ + 0.5f)
                continue;

            float d = Mathf.Abs(trotoarBackZ - b.max.z);
            if (d < bestDist)
            {
                bestDist = d;
                floorTopY = b.max.y;
                connectZ = b.max.z - 0.35f;
            }
        }
    }

    private static void EnsurePadelFloorColliders(GameObject sensePadel)
    {
        foreach (MeshFilter mf in sensePadel.GetComponentsInChildren<MeshFilter>(true))
        {
            Renderer r = mf.GetComponent<Renderer>();
            if (r == null || mf.sharedMesh == null)
                continue;

            Bounds b = r.bounds;
            if (b.size.y <= 0.6f && (b.size.x >= 3f || b.size.z >= 3f))
            {
                if (mf.GetComponent<Collider>() == null)
                    mf.gameObject.AddComponent<MeshCollider>();
            }
        }
    }

    private static void SplitCurbForDriveway(GameObject kanstin, float gapCenterX, float gapWidth)
    {
        Bounds kb = GetObjectBounds(kanstin);
        float gapMinX = gapCenterX - gapWidth * 0.5f;
        float gapMaxX = gapCenterX + gapWidth * 0.5f;

        if (gapMaxX <= kb.min.x || gapMinX >= kb.max.x)
            return;

        Transform parent = kanstin.transform.parent;
        Material mat = kanstin.GetComponent<Renderer>() != null ? kanstin.GetComponent<Renderer>().sharedMaterial : null;
        float height = kb.size.y;
        float depth = kb.size.z;
        float y = kb.center.y;
        float z = kb.center.z;

        float leftLen = gapMinX - kb.min.x;
        if (leftLen > 0.3f)
        {
            CreateCurbPiece(parent, "Kanstin_Trotoar_Barat_L_Kiri",
                new Vector3((kb.min.x + gapMinX) * 0.5f, y, z),
                new Vector3(leftLen, height, depth), mat);
        }

        float rightLen = kb.max.x - gapMaxX;
        if (rightLen > 0.3f)
        {
            CreateCurbPiece(parent, "Kanstin_Trotoar_Barat_L_Kanan",
                new Vector3((gapMaxX + kb.max.x) * 0.5f, y, z),
                new Vector3(rightLen, height, depth), mat);
        }

        kanstin.SetActive(false);
    }

    private static void CreateCurbPiece(Transform parent, string name, Vector3 worldPos, Vector3 size, Material mat)
    {
        GameObject existing = GameObject.Find(name);
        if (existing != null)
            Object.DestroyImmediate(existing);

        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        if (parent != null)
            go.transform.SetParent(parent, true);
        go.transform.position = worldPos;
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = size;
        if (mat != null)
            go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void CreateAsphaltSegment(Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = scale;
        if (mat != null)
            go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void CreateRampBetween(
        Transform parent,
        string name,
        float centerX,
        float width,
        float thickness,
        float startZ,
        float startTopY,
        float endZ,
        float endTopY,
        Material mat)
    {
        Vector3 pStart = new Vector3(centerX, startTopY, startZ);
        Vector3 pEnd = new Vector3(centerX, endTopY, endZ);
        Vector3 delta = pEnd - pStart;
        float length = delta.magnitude;
        if (length < 0.05f)
            return;

        Vector3 forward = delta / length;
        Quaternion rot = Quaternion.LookRotation(forward, Vector3.up);
        Vector3 upNormal = rot * Vector3.up;
        Vector3 centerPos = (pStart + pEnd) * 0.5f - upNormal * (thickness * 0.5f);

        CreateAsphaltSegment(parent, name, centerPos, rot, new Vector3(width, thickness, length), mat);
    }

    private static void CreateCurbBorder(Transform parent, string name, Vector3 pos, float length, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, true);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = new Vector3(0.18f, 0.12f, length);
        if (mat != null)
            go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static Bounds GetObjectBounds(GameObject go)
    {
        Renderer r = go.GetComponent<Renderer>();
        if (r != null)
            return r.bounds;

        Collider c = go.GetComponent<Collider>();
        if (c != null)
            return c.bounds;

        return new Bounds(go.transform.position, Vector3.one);
    }
}

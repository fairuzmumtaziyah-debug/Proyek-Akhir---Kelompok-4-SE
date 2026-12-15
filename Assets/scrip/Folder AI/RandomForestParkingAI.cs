
using System;
using UnityEngine;

[Serializable]
public class ParkingForestData
{
    public int[] classes;
    public ParkingTreeData[] trees;
}

[Serializable]
public class ParkingTreeData
{
    public ParkingNodeData[] nodes;
}

[Serializable]
public class ParkingNodeData
{
    public int feature;
    public float threshold;
    public int left;
    public int right;
    public float[] votes;
}

public class RandomForestParkingAI : MonoBehaviour
{
    [Header("Random Forest Model")]
    public TextAsset modelJson;

    private ParkingForestData forest;
    private bool modelLoaded = false;

    private const int CLASS_COUNT = 3;
    private const int FEATURE_COUNT = 4;

    private void Awake()
    {
        LoadModel();
    }

    // ==========================================
    // LOAD MODEL
    // ==========================================

    public void LoadModel()
    {
        modelLoaded = false;
        forest = null;

        if (modelJson == null)
        {
            Debug.LogError("JSON belum dipasang!");
            return;
        }

        try
        {
            forest = JsonUtility.FromJson<ParkingForestData>(
                modelJson.text
            );

            if (forest == null)
            {
                Debug.LogError("Gagal membaca JSON!");
                return;
            }

            // Urutan kelas model: 0, 1, 2
            forest.classes = new int[] { 0, 1, 2 };
        }
        catch (Exception e)
        {
            Debug.LogError("JSON Error: " + e);
            return;
        }

        if (forest.trees == null || forest.trees.Length == 0)
        {
            Debug.LogError("Data pohon tidak ditemukan!");
            return;
        }

        Debug.Log("=== MODEL BERHASIL DIBACA ===");
        Debug.Log("Nama file: " + modelJson.name);
        Debug.Log("Jumlah kelas: " + forest.classes.Length);
        Debug.Log("Jumlah pohon: " + forest.trees.Length);

        modelLoaded = true;
    }

    // ==========================================
    // RANDOM FOREST PREDICTION
    // ==========================================

    public int Predict(
        float offsetX,
        float offsetZ,
        float angleError,
        float boundaryViolation
    )
    {
        if (!modelLoaded || forest == null)
        {
            Debug.LogError("Model belum siap!");
            return -1;
        }

        float[] input =
        {
            offsetX,
            offsetZ,
            angleError,
            boundaryViolation
        };

        float[] totalVotes = new float[CLASS_COUNT];

        for (int t = 0; t < forest.trees.Length; t++)
        {
            ParkingTreeData tree = forest.trees[t];

            if (tree == null || tree.nodes == null ||
                tree.nodes.Length == 0)
            {
                Debug.LogError("Pohon kosong: " + t);
                return -1;
            }

            int nodeIndex = 0;
            int steps = 0;

            while (true)
            {
                if (nodeIndex < 0 ||
                    nodeIndex >= tree.nodes.Length)
                {
                    Debug.LogError(
                        "Node index tidak valid. Pohon: " + t +
                        ", Node: " + nodeIndex
                    );
                    return -1;
                }

                ParkingNodeData node = tree.nodes[nodeIndex];

                if (node == null)
                {
                    Debug.LogError("Node null pada pohon: " + t);
                    return -1;
                }

                // Leaf node
                if (node.feature < 0)
                    break;

                if (node.feature >= FEATURE_COUNT)
                {
                    Debug.LogError(
                        "Feature index tidak valid: " + node.feature
                    );
                    return -1;
                }

                if (node.left < 0 ||
                    node.left >= tree.nodes.Length ||
                    node.right < 0 ||
                    node.right >= tree.nodes.Length)
                {
                    Debug.LogError("Cabang node tidak valid: " + t);
                    return -1;
                }

                if (input[node.feature] <= node.threshold)
                    nodeIndex = node.left;
                else
                    nodeIndex = node.right;

                steps++;

                if (steps > tree.nodes.Length)
                {
                    Debug.LogError("Loop node terdeteksi!");
                    return -1;
                }
            }

            // Ambil leaf
            ParkingNodeData leaf = tree.nodes[nodeIndex];

            if (leaf.votes == null ||
                leaf.votes.Length != CLASS_COUNT)
            {
                Debug.LogError(
                    "Votes tidak valid pada pohon " + t +
                    ". Panjang: " +
                    (leaf.votes == null ? 0 : leaf.votes.Length)
                );
                return -1;
            }

            for (int i = 0; i < CLASS_COUNT; i++)
            {
                totalVotes[i] += leaf.votes[i];
            }
        }

        // Cari vote tertinggi
        int bestIndex = 0;

        for (int i = 1; i < CLASS_COUNT; i++)
        {
            if (totalVotes[i] > totalVotes[bestIndex])
                bestIndex = i;
        }

        int prediction = forest.classes[bestIndex];

        Debug.Log("=== HASIL RANDOM FOREST ===");

        for (int i = 0; i < CLASS_COUNT; i++)
        {
            Debug.Log(
                "Vote kelas " + forest.classes[i] +
                ": " + totalVotes[i]
            );
        }

        Debug.Log("Prediksi: " + GetLabel(prediction));

        return prediction;
    }

    // ==========================================
    // LABEL
    // ==========================================

    public string GetLabel(int prediction)
    {
        switch (prediction)
        {
            case 0:
                return "Rapi";

            case 1:
                return "Kurang Rapi";

            case 2:
                return "Tidak Rapi";

            default:
                return "Tidak Diketahui";
        }
    }

    // ==========================================
    // TEST PREDICTION
    // ==========================================

    [ContextMenu("Test AI Prediction")]
    private void TestPrediction()
    {
        Debug.Log("=== TEST PREDIKSI AI ===");

        if (!modelLoaded)
        {
            Debug.Log("Memuat ulang model...");
            LoadModel();
        }

        if (!modelLoaded)
            return;

        int result = Predict(
            -0.05f,
            0.23f,
            0.20f,
            0f
        );

        Debug.Log("HASIL AKHIR: " + GetLabel(result));
    }
}
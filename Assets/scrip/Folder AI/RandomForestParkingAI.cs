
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

    [Header("Model Status")]
    public float LastConfidence { get; private set; }
    public bool ModelLoaded => modelLoaded;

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
            Debug.LogError("JSON Error: " + e.Message);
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
    // PREDICTION
    // ==========================================

    // Method lama tetap tersedia agar kompatibel
    // dengan script lain yang memanggil Predict().
    public int Predict(
        float offsetX,
        float offsetZ,
        float angleError,
        float boundaryViolation
    )
    {
        float confidence;

        if (!TryPredict(
            offsetX,
            offsetZ,
            angleError,
            boundaryViolation,
            out int prediction,
            out confidence))
        {
            return -1;
        }

        return prediction;
    }

    // Method baru: prediksi + vote agreement
    public bool TryPredict(
        float offsetX,
        float offsetZ,
        float angleError,
        float boundaryViolation,
        out int prediction,
        out float confidence
    )
    {
        prediction = -1;
        confidence = 0f;
        LastConfidence = 0f;

        if (!modelLoaded || forest == null)
        {
            Debug.LogError("Model belum siap!");
            return false;
        }

        float[] input =
        {
            offsetX,
            offsetZ,
            angleError,
            boundaryViolation
        };

        // Validasi input
        foreach (float value in input)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                Debug.LogError("Input AI tidak valid!");
                return false;
            }
        }

        int[] treeVotes = new int[CLASS_COUNT];

        // Setiap pohon memberikan satu suara
        for (int t = 0; t < forest.trees.Length; t++)
        {
            ParkingTreeData tree = forest.trees[t];

            if (tree == null || tree.nodes == null ||
                tree.nodes.Length == 0)
            {
                Debug.LogError("Pohon kosong: " + t);
                return false;
            }

            int nodeIndex = 0;
            int steps = 0;

            while (true)
            {
                if (nodeIndex < 0 ||
                    nodeIndex >= tree.nodes.Length)
                {
                    Debug.LogError("Node index tidak valid!");
                    return false;
                }

                ParkingNodeData node = tree.nodes[nodeIndex];

                if (node == null)
                {
                    Debug.LogError("Node null pada pohon: " + t);
                    return false;
                }

                // Leaf node
                if (node.feature < 0)
                    break;

                if (node.feature >= FEATURE_COUNT)
                {
                    Debug.LogError("Feature index tidak valid!");
                    return false;
                }

                if (node.left < 0 ||
                    node.left >= tree.nodes.Length ||
                    node.right < 0 ||
                    node.right >= tree.nodes.Length)
                {
                    Debug.LogError("Cabang node tidak valid!");
                    return false;
                }

                if (input[node.feature] <= node.threshold)
                    nodeIndex = node.left;
                else
                    nodeIndex = node.right;

                steps++;

                if (steps > tree.nodes.Length)
                {
                    Debug.LogError("Loop node terdeteksi!");
                    return false;
                }
            }

            // Ambil hasil leaf
            ParkingNodeData leaf = tree.nodes[nodeIndex];

            if (leaf.votes == null ||
                leaf.votes.Length != CLASS_COUNT)
            {
                Debug.LogError("Votes tidak valid pada pohon: " + t);
                return false;
            }

            // Cari kelas dengan nilai votes tertinggi
            int bestClass = 0;

            for (int i = 0; i < CLASS_COUNT; i++)
            {
                float vote = leaf.votes[i];

                if (float.IsNaN(vote) ||
                    float.IsInfinity(vote) ||
                    vote < 0f)
                {
                    Debug.LogError("Nilai votes tidak valid!");
                    return false;
                }

                if (vote > leaf.votes[bestClass])
                    bestClass = i;
            }

            float totalLeafVotes = 0f;

            for (int i = 0; i < CLASS_COUNT; i++)
                totalLeafVotes += leaf.votes[i];

            if (totalLeafVotes <= 0f)
            {
                Debug.LogError("Leaf tidak memiliki votes!");
                return false;
            }

            treeVotes[bestClass]++;
        }

        // Cari kelas yang paling banyak dipilih pohon
        int bestIndex = 0;

        for (int i = 1; i < CLASS_COUNT; i++)
        {
            if (treeVotes[i] > treeVotes[bestIndex])
                bestIndex = i;
        }

        prediction = forest.classes[bestIndex];

        // Vote agreement, bukan probabilitas terkalibrasi
        confidence =
            (float)treeVotes[bestIndex] / forest.trees.Length;

        LastConfidence = confidence;

        Debug.Log("=== HASIL RANDOM FOREST ===");

        for (int i = 0; i < CLASS_COUNT; i++)
        {
            Debug.Log(
                "Vote kelas " + forest.classes[i] +
                ": " + treeVotes[i]
            );
        }

        Debug.Log("Prediksi: " + GetLabel(prediction));
        Debug.Log("Vote Agreement: " + (confidence * 100f) + "%");

        return true;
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
            LoadModel();

        if (!modelLoaded)
            return;

        bool success = TryPredict(
            -0.05f,
            0.23f,
            0.20f,
            0f,
            out int result,
            out float confidence
        );

        if (success)
        {
            Debug.Log("HASIL AKHIR: " + GetLabel(result));
            Debug.Log("CONFIDENCE: " + (confidence * 100f) + "%");
        }
        else
        {
            Debug.LogWarning("AI gagal memberikan prediksi.");
        }
    }
}
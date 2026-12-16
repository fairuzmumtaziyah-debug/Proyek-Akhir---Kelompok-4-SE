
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
    public float LastSoftVotingScore { get; private set; }
    public bool ModelLoaded => modelLoaded;

    private ParkingForestData forest;
    private bool modelLoaded;

    private const int FEATURE_COUNT = 4;
    private const int CLASS_COUNT = 3;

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

        LastConfidence = 0f;
        LastSoftVotingScore = 0f;

        if (modelJson == null)
        {
            Debug.LogError("JSON model belum dipasang!");
            return;
        }

        try
        {
            forest = JsonUtility.FromJson<ParkingForestData>(
                modelJson.text
            );
        }
        catch (Exception e)
        {
            Debug.LogError("JSON Error: " + e.Message);
            return;
        }

        if (forest == null ||
            forest.classes == null ||
            forest.trees == null)
        {
            Debug.LogError("Struktur JSON tidak lengkap!");
            forest = null;
            return;
        }

        if (forest.classes.Length != CLASS_COUNT)
        {
            Debug.LogError("Jumlah kelas harus 3!");
            forest = null;
            return;
        }

        if (forest.trees.Length == 0)
        {
            Debug.LogError("Tidak ada decision tree!");
            forest = null;
            return;
        }

        // Pastikan kelas sesuai dengan label dataset.
        bool hasClass0 = false;
        bool hasClass1 = false;
        bool hasClass2 = false;

        foreach (int classId in forest.classes)
        {
            if (classId == 0) hasClass0 = true;
            else if (classId == 1) hasClass1 = true;
            else if (classId == 2) hasClass2 = true;
            else
            {
                Debug.LogError("ID kelas tidak dikenal: " + classId);
                forest = null;
                return;
            }
        }

        if (!hasClass0 || !hasClass1 || !hasClass2)
        {
            Debug.LogError("Urutan atau isi kelas JSON tidak valid!");
            forest = null;
            return;
        }

        // Validasi struktur semua pohon.
        for (int t = 0; t < forest.trees.Length; t++)
        {
            if (!ValidateTree(forest.trees[t], t))
            {
                Debug.LogError("Validasi gagal pada tree " + t);
                forest = null;
                return;
            }
        }

        modelLoaded = true;

        Debug.Log("=== RANDOM FOREST BERHASIL DIMUAT ===");
        Debug.Log("File: " + modelJson.name);
        Debug.Log("Jumlah kelas: " + forest.classes.Length);
        Debug.Log("Jumlah decision tree: " + forest.trees.Length);
        Debug.Log("Urutan kelas: " +
            string.Join(", ", Array.ConvertAll(
                forest.classes, x => x.ToString())));
    }

    private bool ValidateTree(ParkingTreeData tree, int treeIndex)
    {
        if (tree == null ||
            tree.nodes == null ||
            tree.nodes.Length == 0)
            return false;

        for (int i = 0; i < tree.nodes.Length; i++)
        {
            ParkingNodeData node = tree.nodes[i];

            if (node == null)
                return false;

            if (node.feature < 0)
            {
                if (node.votes == null ||
                    node.votes.Length != CLASS_COUNT)
                    return false;

                float total = 0f;

                for (int c = 0; c < CLASS_COUNT; c++)
                {
                    float vote = node.votes[c];

                    if (float.IsNaN(vote) ||
                        float.IsInfinity(vote) ||
                        vote < 0f)
                        return false;

                    total += vote;
                }

                if (total <= 0f ||
                    float.IsNaN(total) ||
                    float.IsInfinity(total))
                    return false;
            }
            else
            {
                if (node.feature >= FEATURE_COUNT)
                    return false;

                if (float.IsNaN(node.threshold) ||
                    float.IsInfinity(node.threshold))
                    return false;

                if (node.left < 0 ||
                    node.left >= tree.nodes.Length ||
                    node.right < 0 ||
                    node.right >= tree.nodes.Length)
                    return false;
            }
        }

        return true;
    }

    // ==========================================
    // PREDICTION - COMPATIBILITY
    // ==========================================

    public int Predict(
        float offsetX,
        float offsetZ,
        float angleError,
        float boundaryViolation)
    {
        if (TryPredict(
            offsetX,
            offsetZ,
            angleError,
            boundaryViolation,
            out int prediction,
            out float confidence))
        {
            return prediction;
        }

        return -1;
    }

    // ==========================================
    // PREDICTION - SOFT VOTING
    // ==========================================

    public bool TryPredict(
        float offsetX,
        float offsetZ,
        float angleError,
        float boundaryViolation,
        out int prediction,
        out float confidence)
    {
        prediction = -1;
        confidence = 0f;

        LastConfidence = 0f;
        LastSoftVotingScore = 0f;

        if (!modelLoaded || forest == null)
        {
            Debug.LogError("Random Forest belum siap!");
            return false;
        }

        float[] input =
        {
            offsetX,
            offsetZ,
            angleError,
            boundaryViolation
        };

        foreach (float value in input)
        {
            if (float.IsNaN(value) ||
                float.IsInfinity(value))
            {
                Debug.LogError("Input AI tidak valid!");
                return false;
            }
        }

        // Akumulasi distribusi probabilitas seluruh tree.
        float[] softVotes = new float[CLASS_COUNT];

        // Jumlah tree yang memilih setiap kelas.
        int[] hardVotes = new int[CLASS_COUNT];

        for (int t = 0; t < forest.trees.Length; t++)
        {
            ParkingTreeData tree = forest.trees[t];

            int nodeIndex = 0;
            int steps = 0;

            // Traversal decision tree.
            while (true)
            {
                if (nodeIndex < 0 ||
                    nodeIndex >= tree.nodes.Length)
                {
                    Debug.LogError("Node index tidak valid!");
                    return false;
                }

                ParkingNodeData node = tree.nodes[nodeIndex];

                // Leaf node.
                if (node.feature < 0)
                    break;

                if (input[node.feature] <= node.threshold)
                    nodeIndex = node.left;
                else
                    nodeIndex = node.right;

                steps++;

                if (steps > tree.nodes.Length)
                {
                    Debug.LogError("Loop pada decision tree!");
                    return false;
                }
            }

            ParkingNodeData leaf = tree.nodes[nodeIndex];

            // Normalisasi distribusi leaf.
            float totalLeafVotes = 0f;

            for (int c = 0; c < CLASS_COUNT; c++)
                totalLeafVotes += leaf.votes[c];

            if (totalLeafVotes <= 0f ||
                float.IsNaN(totalLeafVotes) ||
                float.IsInfinity(totalLeafVotes))
                return false;

            int bestTreeClass = 0;

            for (int c = 0; c < CLASS_COUNT; c++)
            {
                float probability =
                    leaf.votes[c] / totalLeafVotes;

                softVotes[c] += probability;

                if (probability >
                    leaf.votes[bestTreeClass] / totalLeafVotes)
                {
                    bestTreeClass = c;
                }
            }

            hardVotes[bestTreeClass]++;
        }

        // ======================================
        // HASIL SOFT VOTING
        // ======================================

        int bestSoftIndex = 0;

        for (int c = 1; c < CLASS_COUNT; c++)
        {
            if (softVotes[c] > softVotes[bestSoftIndex])
                bestSoftIndex = c;
        }

        prediction = forest.classes[bestSoftIndex];

        LastSoftVotingScore =
            softVotes[bestSoftIndex] / forest.trees.Length;

        // ======================================
        // HASIL HARD VOTING / VOTE AGREEMENT
        // ======================================

        int bestHardIndex = 0;

        for (int c = 1; c < CLASS_COUNT; c++)
        {
            if (hardVotes[c] > hardVotes[bestHardIndex])
                bestHardIndex = c;
        }

        // Perbaikan:
        // Confidence mengikuti kelas hasil Soft Voting.
        confidence =
            (float)hardVotes[bestSoftIndex] /
            forest.trees.Length;

        LastConfidence = confidence;

        Debug.Log("=== RANDOM FOREST RESULT ===");

        for (int c = 0; c < CLASS_COUNT; c++)
        {
            Debug.Log(
                "Class " + forest.classes[c] +
                " | Soft Vote: " + softVotes[c] /
                forest.trees.Length +
                " | Hard Vote: " + hardVotes[c]
            );
        }

        Debug.Log("Prediksi Soft Voting: " +
            GetLabel(prediction));

        Debug.Log("Vote Agreement: " +
            (confidence * 100f) + "%");

        Debug.Log("Soft Voting Score: " +
            (LastSoftVotingScore * 100f) + "%");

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
            Debug.Log("VOTE AGREEMENT: " +
                (confidence * 100f) + "%");
        }
        else
        {
            Debug.LogWarning("Prediksi gagal!");
        }
    }
}
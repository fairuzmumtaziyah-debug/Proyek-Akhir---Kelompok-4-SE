
using System;
using System.IO;
using System.Globalization;
using UnityEngine;

public class ParkingDatasetCollector : MonoBehaviour
{
    [Header("Referensi Sistem Pembacaan Parkir")]
    public ParkingAlignmentData parkingData;

    private string filePath;

    void Start()
    {
        filePath = Path.Combine(
            Application.persistentDataPath,
            "ParkingDataset.csv"
        );

        // Buat file dan header jika belum tersedia
        if (!File.Exists(filePath))
        {
            File.WriteAllText(
                filePath,
                "offset_x,offset_z,angle_error,boundary_violation,label\n"
            );
        }

        Debug.Log("Dataset tersimpan di: " + filePath);
    }

    void Update()
    {
        if (parkingData == null)
            return;

        // F6 = Rapi
        if (Input.GetKeyDown(KeyCode.F6))
            SaveSample(0);

        // F7 = Kurang Rapi
        if (Input.GetKeyDown(KeyCode.F7))
            SaveSample(1);

        // F8 = Tidak Rapi
        if (Input.GetKeyDown(KeyCode.F8))
            SaveSample(2);
    }

    void SaveSample(int label)
    {
        string boundary = parkingData.boundary_violation ? "1" : "0";

        string row =
            parkingData.offset_x.ToString("F4", CultureInfo.InvariantCulture) + "," +
            parkingData.offset_z.ToString("F4", CultureInfo.InvariantCulture) + "," +
            parkingData.angle_error.ToString("F4", CultureInfo.InvariantCulture) + "," +
            boundary + "," +
            label + "\n";

        File.AppendAllText(filePath, row);

        string category = label switch
        {
            0 => "Rapi",
            1 => "Kurang Rapi",
            2 => "Tidak Rapi",
            _ => "Tidak Diketahui"
        };

        Debug.Log(
            $"DATA TERSIMPAN | {category} | {row.Trim()}"
        );
    }
}
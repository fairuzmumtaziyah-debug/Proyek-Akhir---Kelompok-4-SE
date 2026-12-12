
using UnityEngine;

public class GateTest : MonoBehaviour
{
    public GateController gate;

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.O))
        {
            gate.OpenGate();
        }

        if (Input.GetKeyDown(KeyCode.P))
        {
            gate.CloseGate();
        }
    }
}

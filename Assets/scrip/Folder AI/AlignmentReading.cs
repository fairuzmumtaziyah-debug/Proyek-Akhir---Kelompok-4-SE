using System;

[Serializable]
public struct AlignmentReading
{
    public float offsetX;
    public float offsetZ;
    public float angleError;
    public bool boundaryViolation;

    public AlignmentReading(
        float offsetX,
        float offsetZ,
        float angleError,
        bool boundaryViolation)
    {
        this.offsetX = offsetX;
        this.offsetZ = offsetZ;
        this.angleError = angleError;
        this.boundaryViolation = boundaryViolation;
    }
}

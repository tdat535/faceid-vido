namespace ZKFaceAPI.Models;

public class ZKDeviceConfig
{
    public string IP { get; set; } = "";
    public int Port { get; set; } = 4370;
    public int CommKey { get; set; } = 0;
    public int MachineNumber { get; set; } = 1;
}

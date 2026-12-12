using ZKFaceAPI.Services;

namespace ZKFaceAPI.Models;

public class DeviceStatusDto
{
    public string ip { get; set; } = "";
    public bool connected { get; set; }
    public DeviceInfo? info { get; set; }
}

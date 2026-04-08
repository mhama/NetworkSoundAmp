using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using NetworkSoundAmp.Services;

namespace NetworkSoundAmp.Network;

public class NetworkInterfaceInfo
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public IPAddress Address { get; init; } = IPAddress.Any;
    public string DisplayName => $"{Name} ({Address})";
}

public class NetworkInterfaceManager
{
    private readonly Logger _logger;

    public NetworkInterfaceManager(Logger logger)
    {
        _logger = logger;
    }

    public List<NetworkInterfaceInfo> GetAvailableInterfaces()
    {
        var result = new List<NetworkInterfaceInfo>();

        try
        {
            var interfaces = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces();

            foreach (var ni in interfaces)
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;
                if (!ni.SupportsMulticast)
                    continue;

                var ipProps = ni.GetIPProperties();
                foreach (var addr in ipProps.UnicastAddresses)
                {
                    if (addr.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        result.Add(new NetworkInterfaceInfo
                        {
                            Id = ni.Id,
                            Name = ni.Name,
                            Description = ni.Description,
                            Address = addr.Address
                        });
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Failed to enumerate network interfaces: {ex.Message}", "NIC");
        }

        return result;
    }

    public NetworkInterfaceInfo? FindById(string id)
    {
        return GetAvailableInterfaces().FirstOrDefault(n => n.Id == id);
    }

    public IPAddress GetLocalAddress(string? interfaceId)
    {
        if (interfaceId != null)
        {
            var nic = FindById(interfaceId);
            if (nic != null)
                return nic.Address;

            _logger.Warning($"NIC '{interfaceId}' not found, using default.", "NIC");
        }

        // Fallback: pick first suitable interface
        var interfaces = GetAvailableInterfaces();
        if (interfaces.Count > 0)
            return interfaces[0].Address;

        return IPAddress.Any;
    }
}

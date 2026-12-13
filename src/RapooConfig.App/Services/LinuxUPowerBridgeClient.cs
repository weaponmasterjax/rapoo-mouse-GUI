using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using RapooConfig.Protocol.Models;

namespace RapooConfig.App.Services;

/// <summary>
/// Pushes wireless peripheral battery levels to the systemd socket-activated rapoo-upower-bridge
/// so UPower exposes the device in KDE Plasma and GNOME battery panels.
/// </summary>
public sealed class LinuxUPowerBridgeClient : IDisposable
{
    public const string DefaultSocketPath = "/run/rapoo-upower-bridge.sock";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Socket? _socket;
    private string? _lastKey;
    private string? _lastName;
    private int _lastBattery = int.MinValue;
    private bool _lastCharging;
    private bool _disposed;

    public bool IsConnectedToBridge => _socket is { Connected: true };

    public async Task SyncBatteryAsync(DeviceProfileDescriptor descriptor, bool isConnected, int batteryPercent, bool isCharging = false)
    {
        if (!OperatingSystem.IsLinux() || _disposed)
            return;

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!isConnected || (!descriptor.IsWireless && !isCharging) || batteryPercent < 0)
            {
                if (_lastBattery != -1)
                {
                    await SendLineLockedAsync("{\"op\":\"clear\"}\n").ConfigureAwait(false);
                    _lastBattery = -1;
                    _lastCharging = false;
                    _lastKey = null;
                    _lastName = null;
                }
                return;
            }

            int clamped = Math.Clamp(batteryPercent, 0, 100);
            string key = $"{descriptor.Vid:X4}:{descriptor.Pid:X4}";
            if (_socket is { Connected: true } &&
                _lastKey == key &&
                _lastName == descriptor.ModelName &&
                _lastBattery == clamped &&
                _lastCharging == isCharging)
            {
                return;
            }

            string payload = JsonSerializer.Serialize(new
            {
                op = "update",
                key,
                name = descriptor.ModelName,
                kind = descriptor.DeviceKind.ToString(),
                vid = descriptor.Vid,
                pid = descriptor.Pid,
                battery = clamped,
                charging = isCharging
            }) + "\n";

            if (await SendLineLockedAsync(payload).ConfigureAwait(false))
            {
                _lastKey = key;
                _lastName = descriptor.ModelName;
                _lastBattery = clamped;
                _lastCharging = isCharging;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<bool> SendLineLockedAsync(string line)
    {
        if (!File.Exists(DefaultSocketPath))
        {
            CloseSocketLocked();
            return false;
        }

        try
        {
            if (_socket is null || !_socket.Connected)
            {
                CloseSocketLocked();
                var sock = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                await sock.ConnectAsync(new UnixDomainSocketEndPoint(DefaultSocketPath)).ConfigureAwait(false);
                _socket = sock;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(line);
            await _socket.SendAsync(bytes, SocketFlags.None).ConfigureAwait(false);
            return true;
        }
        catch
        {
            CloseSocketLocked();
            return false;
        }
    }

    private void CloseSocketLocked()
    {
        try
        {
            _socket?.Dispose();
        }
        catch
        {
            // Ignore cleanup errors
        }
        _socket = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_socket is { Connected: true })
            {
                byte[] bytes = Encoding.UTF8.GetBytes("{\"op\":\"clear\"}\n");
                _socket.Send(bytes);
            }
        }
        catch
        {
            // Ignore shutdown errors
        }
        CloseSocketLocked();
        _gate.Dispose();
    }
}

using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;
using PadBridge.Core;

namespace PadBridge;

/// <summary>
/// A virtual Xbox 360 controller on the ViGEmBus driver. Thread-safe: Connect/Dispose may run on the UI thread
/// while Submit runs on the output thread.
/// </summary>
internal sealed class VirtualPad : IDisposable
{
    private readonly object _sync = new();
    private ViGEmClient? _client;
    private IXbox360Controller? _pad;
    private volatile ControllerStatus _status = ControllerStatus.Unknown;
    private volatile string? _lastError;
    private bool _disposed;

    public ControllerStatus Status => _status;

    /// <summary>User-readable reason when Status is DriverMissing or Error.</summary>
    public string? LastError => _lastError;

    /// <summary>The exception behind the last connect/submit failure (for logs and the self-test).</summary>
    public Exception? LastException { get; private set; }

    /// <summary>(Re)creates the client and plugs in a controller. Never throws; the outcome is in Status/LastError.</summary>
    public void Connect()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            ReleaseUnsafe(sendNeutral: false);
            try
            {
                _client = new ViGEmClient();
                var pad = _client.CreateXbox360Controller();
                pad.AutoSubmitReport = false;
                pad.Connect();
                _pad = pad;
                _status = ControllerStatus.Connected;
                _lastError = null;
                LastException = null;
            }
            catch (VigemBusNotFoundException ex)
            {
                LastException = ex;
                ReleaseUnsafe(sendNeutral: false);
                _status = ControllerStatus.DriverMissing;
                _lastError = "Chưa cài driver ViGEmBus. Hãy cài ViGEmBus rồi bấm \"Thử kết nối lại\".";
            }
            catch (VigemBusVersionMismatchException ex)
            {
                LastException = ex;
                ReleaseUnsafe(sendNeutral: false);
                _status = ControllerStatus.Error;
                _lastError = "Driver ViGEmBus không tương thích. Hãy cài bản ViGEmBus mới nhất (1.22.0).";
            }
            catch (VigemBusAccessFailedException ex)
            {
                LastException = ex;
                ReleaseUnsafe(sendNeutral: false);
                _status = ControllerStatus.Error;
                _lastError = "Không mở được driver ViGEmBus: " + ex.Message;
            }
            catch (VigemNoFreeSlotException ex)
            {
                LastException = ex;
                ReleaseUnsafe(sendNeutral: false);
                _status = ControllerStatus.Error;
                _lastError = "Không còn cổng tay cầm trống (Windows hỗ trợ tối đa 4 tay cầm Xbox).";
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                // Seen when the bus works but Windows can't start the Xbox 360 child device
                // (no XUSB driver, e.g. Windows Server / some stripped Windows builds, or a pending reboot).
                LastException = ex;
                ReleaseUnsafe(sendNeutral: false);
                _status = ControllerStatus.Error;
                _lastError = "Driver ViGEmBus đã có nhưng Windows không bật được tay cầm Xbox 360 ảo. " +
                             "Hãy khởi động lại máy rồi bấm \"Thử kết nối lại\". Nếu vẫn lỗi, Windows của bạn có thể thiếu " +
                             $"driver tay cầm Xbox 360 (xusb22). Chi tiết: {ex.Message}";
            }
            catch (Exception ex)
            {
                LastException = ex;
                ReleaseUnsafe(sendNeutral: false);
                _status = ControllerStatus.Error;
                _lastError = $"Không kết nối được tay cầm ảo ({ex.GetType().Name}): {ex.Message}";
            }
        }
    }

    /// <summary>Sends one report. Returns false if the controller is not connected or the submit failed.</summary>
    public bool Submit(in GamepadState state)
    {
        lock (_sync)
        {
            var pad = _pad;
            if (pad == null || _status != ControllerStatus.Connected)
                return false;

            try
            {
                Write(pad, state);
                pad.SubmitReport();
                return true;
            }
            catch (Exception ex)
            {
                LastException = ex;
                _status = ControllerStatus.Error;
                _lastError = "Mất kết nối tay cầm ảo: " + ex.Message + " Bấm \"Thử kết nối lại\".";
                return false;
            }
        }
    }

    private static void Write(IXbox360Controller pad, in GamepadState s)
    {
        pad.SetButtonsFull((ushort)s.Buttons);
        pad.SetSliderValue(Xbox360Slider.LeftTrigger, s.LeftTrigger);
        pad.SetSliderValue(Xbox360Slider.RightTrigger, s.RightTrigger);
        pad.SetAxisValue(Xbox360Axis.LeftThumbX, s.LeftX);
        pad.SetAxisValue(Xbox360Axis.LeftThumbY, s.LeftY);
        pad.SetAxisValue(Xbox360Axis.RightThumbX, s.RightX);
        pad.SetAxisValue(Xbox360Axis.RightThumbY, s.RightY);
    }

    /// <summary>Caller holds _sync.</summary>
    private void ReleaseUnsafe(bool sendNeutral)
    {
        var pad = _pad;
        _pad = null;
        if (pad != null)
        {
            try
            {
                if (sendNeutral)
                {
                    Write(pad, GamepadState.Neutral);
                    pad.SubmitReport();
                }
            }
            catch { /* best effort */ }
            try { pad.Disconnect(); } catch { /* already gone */ }
        }

        var client = _client;
        _client = null;
        if (client != null)
        {
            try { client.Dispose(); } catch { /* ignore */ }
        }
    }

    /// <summary>Sends a neutral report, unplugs the controller and closes the driver handle. Idempotent.</summary>
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;
            _disposed = true;
            ReleaseUnsafe(sendNeutral: _status == ControllerStatus.Connected);
            _status = ControllerStatus.Unknown;
        }
    }
}

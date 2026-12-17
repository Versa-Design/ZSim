using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using ZSim.Core.Devices.Bridge;

namespace ZSim.BleBridge.WinRt
{
    /// <summary>Turns Windows GATT outcomes into protocol error codes (PROTOCOL.md, "Errors").</summary>
    internal static class GattErrors
    {
        private const int AccessDeniedHResult = unchecked((int)0x80070005);
        private const int ObjectClosedHResult = unchecked((int)0x80000013);
        private const int DeviceNotConnectedHResult = unchecked((int)0x8007048F);

        /// <summary>Throws the protocol error for a status other than Success.</summary>
        public static void Check(GattCommunicationStatus status, byte? protocolError, string operation, string device, bool paired)
        {
            switch (status)
            {
                case GattCommunicationStatus.Success:
                    return;
                case GattCommunicationStatus.AccessDenied:
                    throw new BridgeException(BridgeProtocol.Errors.AccessDenied, AccessDeniedMessage(operation, device, paired));
                case GattCommunicationStatus.Unreachable:
                    throw new BridgeException(
                        BridgeProtocol.Errors.Unreachable,
                        device + " is unreachable (" + operation + "): switched off, out of range, or the link dropped.");
                case GattCommunicationStatus.ProtocolError:
                    int code = protocolError ?? 0;
                    throw new BridgeException(
                        BridgeProtocol.Errors.ProtocolError,
                        operation + " failed with ATT error 0x" + code.ToString("X2", CultureInfo.InvariantCulture) + " (" + AttErrorName(code) + ").",
                        code);
                default:
                    throw new BridgeException(BridgeProtocol.Errors.Internal, operation + " failed: " + status + ".");
            }
        }

        /// <summary>The ZBikes refuse pairing; a pairing entry in Windows Settings is the usual reason Windows denies access.</summary>
        public static string AccessDeniedMessage(string operation, string device, bool paired)
        {
            return "Windows denied GATT access to " + device + " (" + operation + "). "
                + (paired ? "It is paired in Windows Settings: " : "If it is paired in Windows Settings, ")
                + "remove it in Settings > Bluetooth & devices and connect again; the bike must not be paired.";
        }

        /// <summary>A Windows Runtime exception during an operation, as a protocol error; null to let it through (cancellation).</summary>
        public static Exception Translate(Exception exception, string operation, string device, bool closed, bool paired)
        {
            if (exception is BridgeException || exception is OperationCanceledException)
            {
                return exception;
            }

            if (closed || exception is ObjectDisposedException || exception.HResult == ObjectClosedHResult || exception.HResult == DeviceNotConnectedHResult)
            {
                return new BridgeException(BridgeProtocol.Errors.NotConnected, "The link to " + device + " is closed (" + operation + ").");
            }

            if (exception.HResult == AccessDeniedHResult || exception is UnauthorizedAccessException)
            {
                return new BridgeException(BridgeProtocol.Errors.AccessDenied, AccessDeniedMessage(operation, device, paired));
            }

            string hresult = exception is COMException || exception.HResult != 0
                ? " (0x" + exception.HResult.ToString("X8", CultureInfo.InvariantCulture) + ")"
                : string.Empty;
            return new BridgeException(BridgeProtocol.Errors.Internal, operation + " failed: " + exception.Message.Trim() + hresult);
        }

        /// <summary>Bluetooth Core Vol 3 Part F 3.4.1.1, plus the common profile codes.</summary>
        public static string AttErrorName(int code)
        {
            switch (code)
            {
                case 0x01: return "Invalid Handle";
                case 0x02: return "Read Not Permitted";
                case 0x03: return "Write Not Permitted";
                case 0x04: return "Invalid PDU";
                case 0x05: return "Insufficient Authentication";
                case 0x06: return "Request Not Supported";
                case 0x07: return "Invalid Offset";
                case 0x08: return "Insufficient Authorization";
                case 0x0D: return "Invalid Attribute Value Length";
                case 0x0E: return "Unlikely Error";
                case 0x0F: return "Insufficient Encryption";
                case 0x11: return "Insufficient Resources";
                case 0xFC: return "Write Request Rejected";
                case 0xFD: return "CCCD Improperly Configured";
                case 0xFE: return "Procedure Already in Progress";
                case 0xFF: return "Out of Range";
                default: return code >= 0x80 && code <= 0x9F ? "application error" : "unknown";
            }
        }

        /// <summary>"RadioNotAvailable" → "radioNotAvailable", the protocol's spelling of reasons.</summary>
        public static string CamelCase(string name)
        {
            return string.IsNullOrEmpty(name) ? "unknown" : char.ToLowerInvariant(name[0]) + name.Substring(1);
        }
    }
}

#nullable enable
using System;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>
    /// A failed bridge operation: the bridge answered with an error (<see cref="Code"/> is one of
    /// <see cref="BridgeProtocol.Errors"/>), or the client gave up because no bridge was running or it exited.
    /// Back ends of <see cref="BridgeServer"/> throw it too, to choose the code the client receives.
    /// </summary>
    public sealed class BridgeException : Exception
    {
        public BridgeException(string code, string message, int? attError = null)
            : base(message)
        {
            Code = string.IsNullOrEmpty(code) ? BridgeProtocol.Errors.Internal : code;
            AttError = attError;
        }

        /// <summary>The protocol error code, for example <c>accessDenied</c> or <c>notConnected</c>.</summary>
        public string Code { get; }

        /// <summary>The ATT error code of a <c>protocolError</c>, when the stack reported one.</summary>
        public int? AttError { get; }

        /// <summary>
        /// Windows refused GATT access: on a ZBike usually because it is paired in Windows Settings
        /// (Bluetooth and devices); removing it there fixes it.
        /// </summary>
        public bool IsAccessDenied
        {
            get { return Code == BridgeProtocol.Errors.AccessDenied; }
        }
    }
}

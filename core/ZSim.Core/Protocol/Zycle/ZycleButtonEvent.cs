#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Protocol.Zycle
{
    /// <summary>How long a handlebar button was held, as the firmware classifies it.</summary>
    public enum ZycleButtonPress : byte
    {
        /// <summary>Released before one second; reported 120 ms after the release.</summary>
        Short = 0x00,

        /// <summary>Held for one second; reported once, while still held.</summary>
        Long = 0x01,
    }

    /// <summary>Where a press came from (frames of V1.14 have no such octet and are real presses).</summary>
    public enum ZycleButtonSource : byte
    {
        /// <summary>A real button on the bars.</summary>
        Button = 0x00,

        /// <summary>A press that a command injected, not a finger on a button.</summary>
        Virtual = 0x01,
    }

    /// <summary>The keymap function codes Button Event carries as controller inputs.</summary>
    public static class ZycleButtonFunction
    {
        public const byte Left = 0x50;
        public const byte Up = 0x51;
        public const byte Right = 0x52;
        public const byte Down = 0x53;
        public const byte Select = 0x54;
        public const byte Back = 0x55;

        /// <summary>Starts a boost in ZSim.</summary>
        public const byte Enable = 0x56;

        /// <summary>Interacts with other riders (a thumbs-up); ZSim logs it.</summary>
        public const byte ThumbsUp = 0x57;

        /// <summary>The ZBike 2.0 has no keymap: its button 1 always sends this (sprocket down, easier) ...</summary>
        public const byte SprocketDown = 0x40;

        /// <summary>... and its button 2 this (sprocket up, harder).</summary>
        public const byte SprocketUp = 0x30;
    }

    /// <summary>
    /// One Button Event frame (characteristic db6d0007-...; Infinity firmware 1.42 and later; the Source octet is absent in
    /// firmware): every press of a handlebar button, whatever it is mapped to, at the moment the firmware classifies it.
    /// Sequence, button, press type, mapped function and source.
    /// </summary>
    public readonly struct ZycleButtonEvent : IEquatable<ZycleButtonEvent>
    {
        /// <summary>First and last button number: on the Infinity 1 to 4 are the left shifter, 5 to 8 the right; the ZBike 2.0 has 1 (down) and 2 (up).</summary>
        public const byte FirstButton = 1;

        public const byte LastButton = 8;

        public ZycleButtonEvent(byte sequence, byte button, ZycleButtonPress press, byte function, ZycleButtonSource source = ZycleButtonSource.Button)
        {
            Sequence = sequence;
            Button = button;
            Press = press;
            Function = function;
            Source = source;
        }

        /// <summary>Counts the events from 1 after power-up, wrapping from 255 to 0: a repeat is the same event again, a jump is a lost one.</summary>
        public byte Sequence { get; }

        /// <summary>The button, 1 to 8.</summary>
        public byte Button { get; }

        public ZycleButtonPress Press { get; }

        /// <summary>The keymap function code this press is mapped to in the bike (0x01 none, 0x30 sprocket up, 0x50 to 0x57 controller inputs ...).</summary>
        public byte Function { get; }

        /// <summary>A real button, or a press that a command injected (an app pressing for the rider).</summary>
        public ZycleButtonSource Source { get; }

        /// <summary>Buttons 1 to 4.</summary>
        public bool IsLeftShifter
        {
            get { return Button >= 1 && Button <= 4; }
        }

        /// <summary>
        /// Buttons 3 to 6: the four the default keymap does not shift with (they carry the controller inputs), which
        /// ZSim uses for its own actions.
        /// </summary>
        public bool IsInnerButton
        {
            get { return Button >= 3 && Button <= 6; }
        }

        public bool Equals(ZycleButtonEvent other)
        {
            return Sequence == other.Sequence && Button == other.Button && Press == other.Press && Function == other.Function && Source == other.Source;
        }

        public override bool Equals(object? obj)
        {
            return obj is ZycleButtonEvent other && Equals(other);
        }

        public override int GetHashCode()
        {
            return ((Sequence << 24) | (Button << 16) | ((byte)Press << 8) | Function) ^ ((int)Source << 30);
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "#{0} button {1} {2} (0x{3:X2}){4}",
                Sequence,
                Button,
                Press,
                Function,
                Source == ZycleButtonSource.Virtual ? " virtual" : string.Empty);
        }
    }

    /// <summary>
    /// Codec for the Zycle Button Event characteristic (db6d0007-..., Notify): five octets, four
    /// before (no source: a real press). See <see cref="ZycleButtonEvent"/>. The app only decodes; <see cref="Encode"/>
    /// exists for the simulated bike and tests.
    /// </summary>
    public static class ZycleButtonEventCodec
    {
        public const string CharacteristicUuid = ZycleUuids.ButtonEvent;

        /// <summary>Octets of a frame with the source octet.</summary>
        public const int WireLength = 5;

        /// <summary>Octets of a frame, without the source.</summary>
        public const int MinimumLength = 4;

        public static byte[] Encode(ZycleButtonEvent frame)
        {
            return new[] { frame.Sequence, frame.Button, (byte)frame.Press, frame.Function, (byte)frame.Source };
        }

        /// <summary>Decodes a frame or throws <see cref="ProtocolFormatException"/> when it is not a valid one.</summary>
        public static ZycleButtonEvent Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out ZycleButtonEvent frame))
            {
                throw new ProtocolFormatException(
                    "Zycle Button Event: expected " + MinimumLength + " or " + WireLength + " octets with a button from 1 to 8, a press type of 0 or 1 and a source of 0 or 1, got "
                    + data.Length + " octets.");
            }

            return frame;
        }

        /// <summary>
        /// Decodes a frame; false when it is shorter than four octets, the button is not 1 to 8, the press type is neither
        /// short nor long or the source is neither a button nor virtual. A four-octet frame (V1.14) is a real press.
        /// Octets after the fifth are ignored (room for later firmware). Never throws or allocates.
        /// </summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out ZycleButtonEvent frame)
        {
            byte source = data.Length >= WireLength ? data[4] : (byte)ZycleButtonSource.Button;
            if (data.Length < MinimumLength
                || data[1] < ZycleButtonEvent.FirstButton
                || data[1] > ZycleButtonEvent.LastButton
                || data[2] > (byte)ZycleButtonPress.Long
                || source > (byte)ZycleButtonSource.Virtual)
            {
                frame = default;
                return false;
            }

            frame = new ZycleButtonEvent(data[0], data[1], (ZycleButtonPress)data[2], data[3], (ZycleButtonSource)source);
            return true;
        }
    }
}

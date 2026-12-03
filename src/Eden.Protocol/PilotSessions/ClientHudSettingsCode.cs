using System.Security.Cryptography;
using System.Text;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

internal static class ClientHudSettingsCode
{
    // Build 3662168 shipUI.py and slotsContainer.py use these settings and defaults for the HUD checkboxes.
    internal const string TooltipsField = "showModuleTooltips";
    internal const string EmptySlotsField = "showEmptySlots";
    private const byte BuildMap = 105;
    private const byte LoadGlobal = 116;
    private const byte LoadAttribute = 106;
    private const byte LoadConstant = 100;
    private const byte CallFunction = 131;
    private const byte StoreMap = 54;
    private const byte ReturnValue = 83;

    // Preserve the existing Python 2.7 marshal of (lambda: {}).__code__ for accounts outside enrollment.
    private static readonly byte[] s_disabled = BlueMarshal.Encode(
        Convert.FromHexString(
            "630000000000000000010000004300000073040000006900005328010000004E280000000028000000002800000000280000"
                + "000074080000003C737472696E673E74080000003C6C616D6264613E010000007300000000"
        )
    );
    private static readonly Lazy<byte[]> s_enabled = new(Build);

    internal static SignedSettings Sign(RSA key, bool enabled)
    {
        byte[] code = enabled ? s_enabled.Value : s_disabled;
        byte[] signature = key.SignData(PilotLoginWire.HashArgument(code), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return new(code, signature);
    }

    private static byte[] Build()
    {
        // SettingsSvc verifies then installs a Python 2.7 function code object, not the login challenge's expression string.
        using MemoryStream bytes = new();
        using BinaryWriter writer = new(bytes, Encoding.ASCII, leaveOpen: true);
        writer.Write((byte)'c');
        writer.Write(0); // Arguments.
        writer.Write(0); // Locals.
        writer.Write(5); // Maximum stack depth.
        writer.Write(0x43); // Optimized function, new locals, no free variables.
        MarshalString(writer, [BuildMap, 2, 0, .. ReadOption(1, 2), .. ReadOption(3, 4), ReturnValue]);
        MarshalTupleHeader(writer, 5); // Constants.
        writer.Write((byte)'N');
        MarshalString(writer, Encoding.ASCII.GetBytes(TooltipsField));
        writer.Write((byte)'T');
        MarshalString(writer, Encoding.ASCII.GetBytes(EmptySlotsField));
        writer.Write((byte)'F');
        MarshalTupleHeader(writer, 5); // Global and attribute names.
        MarshalString(writer, "bool"u8);
        MarshalString(writer, "settings"u8);
        MarshalString(writer, "user"u8);
        MarshalString(writer, "ui"u8);
        MarshalString(writer, "Get"u8);
        MarshalTupleHeader(writer, 0); // Local names.
        MarshalTupleHeader(writer, 0); // Free variables.
        MarshalTupleHeader(writer, 0); // Cell variables.
        MarshalString(writer, "eden-hud-settings"u8); // File name.
        MarshalString(writer, "SettingsInfo"u8); // Function name.
        writer.Write(1); // First source line.
        MarshalString(writer, []); // Line number table.
        return BlueMarshal.Encode(bytes.ToArray());
    }

    // result[field] = bool(settings.user.ui.Get(field, defaultValue))
    private static byte[] ReadOption(byte field, byte defaultValue) =>
        [
            .. Instruction(LoadGlobal, 0), // bool
            .. Instruction(LoadGlobal, 1), // settings
            .. Instruction(LoadAttribute, 2), // user
            .. Instruction(LoadAttribute, 3), // ui
            .. Instruction(LoadAttribute, 4), // Get
            .. Instruction(LoadConstant, field),
            .. Instruction(LoadConstant, defaultValue),
            .. Instruction(CallFunction, 2),
            .. Instruction(CallFunction, 1),
            .. Instruction(LoadConstant, field),
            StoreMap,
        ];

    private static byte[] Instruction(byte opcode, byte argument) => [opcode, argument, 0];

    private static void MarshalTupleHeader(BinaryWriter writer, int entries)
    {
        writer.Write((byte)'(');
        writer.Write(entries);
    }

    private static void MarshalString(BinaryWriter writer, ReadOnlySpan<byte> bytes)
    {
        writer.Write((byte)'s');
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }
}

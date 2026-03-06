using System.Buffers.Binary;
using System.Net.Sockets;

namespace Emulator.Modbus;

/// <summary>
/// Handles a single Modbus TCP client connection.
/// Reads MBAP + PDU frames in a loop and dispatches to FC handlers.
///
/// Supported function codes:
///   0x03 — Read Holding Registers
///   0x04 — Read Input Registers
///   0x06 — Write Single Register
///   0x10 — Write Multiple Registers
/// All other FC return Modbus exception 0x01 (Illegal Function).
/// </summary>
internal sealed class ModbusConnection
{
    private const int MbapSize = 7;

    private readonly TcpClient _client;
    private readonly ModbusRegisterStore _store;

    public ModbusConnection(TcpClient client, ModbusRegisterStore store)
    {
        _client = client;
        _store  = store;
    }

    // --- Connection loop ---

    public async Task HandleAsync(CancellationToken ct)
    {
        try
        {
            var stream = _client.GetStream();
            var mbap   = new byte[MbapSize];

            while (!ct.IsCancellationRequested)
            {
                // 1. Read 7-byte MBAP header
                if (!await ReadExactAsync(stream, mbap, MbapSize, ct))
                    break;

                ushort transactionId = BinaryPrimitives.ReadUInt16BigEndian(mbap.AsSpan(0, 2));
                // mbap[2..3] = Protocol ID (not validated)
                int pduLength = BinaryPrimitives.ReadUInt16BigEndian(mbap.AsSpan(4, 2)) - 1; // Length field includes Unit ID byte
                byte unitId   = mbap[6];

                if (pduLength <= 0 || pduLength > 253)
                    break;

                // 2. Read PDU (FC + data)
                var pdu = new byte[pduLength];
                if (!await ReadExactAsync(stream, pdu, pduLength, ct))
                    break;

                // 3. Dispatch and respond
                byte[] responsePdu = Dispatch(unitId, pdu);
                await stream.WriteAsync(BuildFrame(transactionId, unitId, responsePdu), ct);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException)
        {
            // Normal: connection closed, timed out, or server stopped
        }
        finally
        {
            _client.Dispose();
        }
    }

    // --- FC dispatcher ---

    private byte[] Dispatch(byte unitId, byte[] pdu) => pdu[0] switch
    {
        0x03 => HandleReadHolding(unitId, pdu),
        0x04 => HandleReadInput(unitId, pdu),
        0x06 => HandleWriteSingle(unitId, pdu),
        0x10 => HandleWriteMultiple(unitId, pdu),
        _    => ExceptionResponse(pdu[0], 0x01), // Illegal Function
    };

    // --- FC 0x04: Read Input Registers ---

    private byte[] HandleReadInput(byte unitId, byte[] pdu)
    {
        if (pdu.Length < 5)
            return ExceptionResponse(0x04, 0x03); // Illegal Data Value

        int addr  = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(1, 2));
        int count = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(3, 2));

        if (count == 0 || addr + count > _store.InputRegisterCount(unitId))
            return ExceptionResponse(0x04, 0x02); // Illegal Data Address

        var resp = new byte[2 + count * 2];
        resp[0] = 0x04;
        resp[1] = (byte)(count * 2);
        for (int i = 0; i < count; i++)
            BinaryPrimitives.WriteUInt16BigEndian(
                resp.AsSpan(2 + i * 2, 2),
                _store.ReadInputRegisterRaw(unitId, addr + i));
        return resp;
    }

    // --- FC 0x03: Read Holding Registers ---

    private byte[] HandleReadHolding(byte unitId, byte[] pdu)
    {
        if (pdu.Length < 5)
            return ExceptionResponse(0x03, 0x03);

        int addr  = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(1, 2));
        int count = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(3, 2));

        if (count == 0 || _store.HoldingRegisterCount(unitId) == 0 ||
            addr + count > _store.HoldingRegisterCount(unitId))
            return ExceptionResponse(0x03, 0x02);

        var resp = new byte[2 + count * 2];
        resp[0] = 0x03;
        resp[1] = (byte)(count * 2);
        for (int i = 0; i < count; i++)
            BinaryPrimitives.WriteInt16BigEndian(
                resp.AsSpan(2 + i * 2, 2),
                _store.ReadHoldingRegister(unitId, addr + i));
        return resp;
    }

    // --- FC 0x06: Write Single Register ---

    private byte[] HandleWriteSingle(byte unitId, byte[] pdu)
    {
        if (pdu.Length < 5)
            return ExceptionResponse(0x06, 0x03);

        int   addr  = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(1, 2));
        short value = BinaryPrimitives.ReadInt16BigEndian(pdu.AsSpan(3, 2));

        if (_store.HoldingRegisterCount(unitId) == 0 || addr >= _store.HoldingRegisterCount(unitId))
            return ExceptionResponse(0x06, 0x02);

        _store.WriteHoldingRegister(unitId, addr, value);
        return pdu[..5]; // echo: [FC, addrHi, addrLo, valHi, valLo]
    }

    // --- FC 0x10: Write Multiple Registers ---

    private byte[] HandleWriteMultiple(byte unitId, byte[] pdu)
    {
        // PDU: [0x10, addrHi, addrLo, countHi, countLo, byteCount, data...]
        if (pdu.Length < 6)
            return ExceptionResponse(0x10, 0x03);

        int addr  = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(1, 2));
        int count = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(3, 2));
        byte byteCount = pdu[5];

        if (count == 0 || pdu.Length < 6 + count * 2)
            return ExceptionResponse(0x10, 0x03);

        if (byteCount != count * 2)
            return ExceptionResponse(0x10, 0x03);

        if (_store.HoldingRegisterCount(unitId) == 0 ||
            addr + count > _store.HoldingRegisterCount(unitId))
            return ExceptionResponse(0x10, 0x02);

        for (int i = 0; i < count; i++)
            _store.WriteHoldingRegister(unitId, addr + i,
                BinaryPrimitives.ReadInt16BigEndian(pdu.AsSpan(6 + i * 2, 2)));

        // Response: [FC, addrHi, addrLo, countHi, countLo]
        var resp = new byte[5];
        resp[0] = 0x10;
        BinaryPrimitives.WriteUInt16BigEndian(resp.AsSpan(1, 2), (ushort)addr);
        BinaryPrimitives.WriteUInt16BigEndian(resp.AsSpan(3, 2), (ushort)count);
        return resp;
    }

    // --- Helpers ---

    private static byte[] ExceptionResponse(byte fc, byte exceptionCode) =>
        [(byte)(fc | 0x80), exceptionCode];

    /// <summary>
    /// Builds a complete Modbus TCP frame: MBAP header (7 bytes) + PDU.
    /// MBAP Length field = 1 (Unit ID) + PDU length.
    /// </summary>
    private static byte[] BuildFrame(ushort transactionId, byte unitId, byte[] pdu)
    {
        var frame = new byte[7 + pdu.Length];
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(0, 2), transactionId);
        // frame[2..3] = Protocol ID = 0x0000 (default zero)
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(4, 2), (ushort)(1 + pdu.Length));
        frame[6] = unitId;
        pdu.CopyTo(frame, 7);
        return frame;
    }

    /// <summary>
    /// Reads exactly <paramref name="count"/> bytes into <paramref name="buffer"/>,
    /// handling partial reads from TCP stream.
    /// Returns false if the connection is closed before all bytes are received.
    /// </summary>
    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, int count, CancellationToken ct)
    {
        int offset = 0;
        while (offset < count)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, count - offset), ct);
            if (read == 0)
                return false; // Connection closed
            offset += read;
        }
        return true;
    }
}

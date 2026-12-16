package com.nexuscontroller.app.protocol

import java.nio.ByteBuffer
import java.nio.ByteOrder

object ControllerButtons {
    const val NONE: Int = 0
    const val DPAD_UP: Int = 1 shl 0
    const val DPAD_DOWN: Int = 1 shl 1
    const val DPAD_LEFT: Int = 1 shl 2
    const val DPAD_RIGHT: Int = 1 shl 3
    const val START: Int = 1 shl 4
    const val BACK: Int = 1 shl 5
    const val LEFT_THUMB: Int = 1 shl 6
    const val RIGHT_THUMB: Int = 1 shl 7
    const val LEFT_SHOULDER: Int = 1 shl 8
    const val RIGHT_SHOULDER: Int = 1 shl 9
    const val GUIDE: Int = 1 shl 10
    const val A: Int = 1 shl 12
    const val B: Int = 1 shl 13
    const val X: Int = 1 shl 14
    const val Y: Int = 1 shl 15
}

object Crc16Ccitt {
    private val table = IntArray(256) { i ->
        var crc = i shl 8
        for (bit in 0 until 8) {
            crc = if ((crc and 0x8000) != 0) {
                ((crc shl 1) xor 0x1021) and 0xFFFF
            } else {
                (crc shl 1) and 0xFFFF
            }
        }
        crc
    }

    fun compute(buffer: ByteBuffer, length: Int): Int {
        var crc = 0xFFFF
        for (i in 0 until length) {
            val b = buffer.get(i).toInt() and 0xFF
            val index = ((crc ushr 8) xor b) and 0xFF
            crc = ((crc shl 8) xor table[index]) and 0xFFFF
        }
        return crc
    }
}

object NexusProtocolV1 {
    const val PROTOCOL_VERSION: Byte = 1
    const val DEFAULT_DISCOVERY_PORT = 42810
    const val DEFAULT_PAIRING_TCP_PORT = 42811
    const val DEFAULT_INPUT_UDP_PORT = 42812

    // ASCII "NXS1" in Little-Endian uint32: 0x3153584E
    const val MAGIC_VALUE: Int = 0x3153584E

    const val PACKET_TYPE_INPUT_STATE: Byte = 0x10
    const val PACKET_TYPE_HEARTBEAT_PING: Byte = 0x11
    const val PACKET_TYPE_HEARTBEAT_PONG: Byte = 0x12
    const val PACKET_TYPE_RUMBLE_FEEDBACK: Byte = 0x13
    const val PACKET_TYPE_DISCONNECT: Byte = 0x14
    const val PACKET_TYPE_WAKE_RECONNECT: Byte = 0x15

    const val HEADER_SIZE = 28
    const val INPUT_STATE_PACKET_SIZE = 44
    const val HEARTBEAT_PING_PACKET_SIZE = 30
    const val HEARTBEAT_PONG_PACKET_SIZE = 38
    const val RUMBLE_FEEDBACK_PACKET_SIZE = 32
    const val DISCONNECT_PACKET_SIZE = 30
    const val WAKE_RECONNECT_PACKET_SIZE = 30

    /**
     * Zero-allocation writer into a preallocated Little-Endian ByteBuffer (44 bytes).
     */
    fun writeInputState(
        buffer: ByteBuffer,
        sessionToken: Long,
        sequenceNumber: Int,
        timestampUs: Long,
        buttonsMask: Int,
        leftTrigger: Int,
        rightTrigger: Int,
        leftStickX: Short,
        leftStickY: Short,
        rightStickX: Short,
        rightStickY: Short
    ): Int {
        buffer.clear()
        buffer.order(ByteOrder.LITTLE_ENDIAN)
        writeHeader(buffer, PACKET_TYPE_INPUT_STATE, 0, sessionToken, sequenceNumber, timestampUs)
        buffer.putShort((buttonsMask and 0xFFFF).toShort())
        buffer.putShort((leftTrigger.coerceIn(0, 65535)).toShort())
        buffer.putShort((rightTrigger.coerceIn(0, 65535)).toShort())
        buffer.putShort(leftStickX)
        buffer.putShort(leftStickY)
        buffer.putShort(rightStickX)
        buffer.putShort(rightStickY)
        val crc = Crc16Ccitt.compute(buffer, 42)
        buffer.putShort((crc and 0xFFFF).toShort())
        buffer.flip()
        return INPUT_STATE_PACKET_SIZE
    }

    fun writeHeartbeatPing(
        buffer: ByteBuffer,
        sessionToken: Long,
        sequenceNumber: Int,
        clientTimestampUs: Long
    ): Int {
        buffer.clear()
        buffer.order(ByteOrder.LITTLE_ENDIAN)
        writeHeader(buffer, PACKET_TYPE_HEARTBEAT_PING, 0, sessionToken, sequenceNumber, clientTimestampUs)
        val crc = Crc16Ccitt.compute(buffer, 28)
        buffer.putShort((crc and 0xFFFF).toShort())
        buffer.flip()
        return HEARTBEAT_PING_PACKET_SIZE
    }

    fun writeDisconnect(
        buffer: ByteBuffer,
        sessionToken: Long,
        sequenceNumber: Int,
        timestampUs: Long
    ): Int {
        buffer.clear()
        buffer.order(ByteOrder.LITTLE_ENDIAN)
        writeHeader(buffer, PACKET_TYPE_DISCONNECT, 0, sessionToken, sequenceNumber, timestampUs)
        val crc = Crc16Ccitt.compute(buffer, 28)
        buffer.putShort((crc and 0xFFFF).toShort())
        buffer.flip()
        return DISCONNECT_PACKET_SIZE
    }

    data class HeartbeatPong(
        val sessionToken: Long,
        val sequenceNumber: Int,
        val echoedClientTimestampUs: Long,
        val serverTimestampUs: Long
    )

    data class RumbleFeedback(
        val sessionToken: Long,
        val sequenceNumber: Int,
        val largeMotor: Int,
        val smallMotor: Int
    )

    fun tryReadRumbleFeedback(bytes: ByteArray, length: Int): RumbleFeedback? {
        if (length != RUMBLE_FEEDBACK_PACKET_SIZE) return null
        val buffer = ByteBuffer.wrap(bytes, 0, length).order(ByteOrder.LITTLE_ENDIAN)
        if (buffer.getInt(0) != MAGIC_VALUE) return null
        if (buffer.get(4) != PROTOCOL_VERSION) return null
        if (buffer.get(5) != PACKET_TYPE_RUMBLE_FEEDBACK) return null

        val expectedCrc = Crc16Ccitt.compute(buffer, 30)
        val actualCrc = buffer.getShort(30).toInt() and 0xFFFF
        if (expectedCrc != actualCrc) return null

        return RumbleFeedback(
            sessionToken = buffer.getLong(8),
            sequenceNumber = buffer.getInt(16),
            largeMotor = buffer.get(28).toInt() and 0xFF,
            smallMotor = buffer.get(29).toInt() and 0xFF
        )
    }

    fun tryReadHeartbeatPong(bytes: ByteArray, length: Int): HeartbeatPong? {
        if (length != HEARTBEAT_PONG_PACKET_SIZE) return null
        val buffer = ByteBuffer.wrap(bytes, 0, length).order(ByteOrder.LITTLE_ENDIAN)
        if (buffer.getInt(0) != MAGIC_VALUE) return null
        if (buffer.get(4) != PROTOCOL_VERSION) return null
        if (buffer.get(5) != PACKET_TYPE_HEARTBEAT_PONG) return null

        val expectedCrc = Crc16Ccitt.compute(buffer, 36)
        val actualCrc = buffer.getShort(36).toInt() and 0xFFFF
        if (expectedCrc != actualCrc) return null

        return HeartbeatPong(
            sessionToken = buffer.getLong(8),
            sequenceNumber = buffer.getInt(16),
            echoedClientTimestampUs = buffer.getLong(20),
            serverTimestampUs = buffer.getLong(28)
        )
    }

    private fun writeHeader(
        buffer: ByteBuffer,
        packetType: Byte,
        flags: Int,
        sessionToken: Long,
        sequenceNumber: Int,
        timestampUs: Long
    ) {
        buffer.putInt(MAGIC_VALUE)
        buffer.put(PROTOCOL_VERSION)
        buffer.put(packetType)
        buffer.putShort((flags and 0xFFFF).toShort())
        buffer.putLong(sessionToken)
        buffer.putInt(sequenceNumber)
        buffer.putLong(timestampUs)
    }
}

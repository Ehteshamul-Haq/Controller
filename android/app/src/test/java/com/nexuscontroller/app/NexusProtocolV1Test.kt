package com.nexuscontroller.app

import com.nexuscontroller.app.input.ResponseCurveType
import com.nexuscontroller.app.input.SensitivityEngine
import com.nexuscontroller.app.input.StickSensitivityConfig
import com.nexuscontroller.app.protocol.ControllerButtons
import com.nexuscontroller.app.protocol.Crc16Ccitt
import com.nexuscontroller.app.protocol.NexusProtocolV1
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.ByteBuffer
import java.nio.ByteOrder

class NexusProtocolV1Test {

    @Test
    fun inputStatePacket_matchesSharedLayoutAndCrc() {
        val buf = ByteBuffer.allocate(NexusProtocolV1.INPUT_STATE_PACKET_SIZE)
        val buttons = ControllerButtons.A or ControllerButtons.LEFT_SHOULDER or ControllerButtons.DPAD_UP

        val written = NexusProtocolV1.writeInputState(
            buffer = buf,
            sessionToken = 1234567890123456789L,
            sequenceNumber = 42,
            timestampUs = 9876543210L,
            buttonsMask = buttons,
            leftTrigger = 32768,
            rightTrigger = 65535,
            leftStickX = -16384,
            leftStickY = 24576,
            rightStickX = 1000,
            rightStickY = -2000
        )

        assertEquals(44, written)
        buf.order(ByteOrder.LITTLE_ENDIAN)
        assertEquals(NexusProtocolV1.MAGIC_VALUE, buf.getInt(0))
        assertEquals(NexusProtocolV1.PROTOCOL_VERSION, buf.get(4))
        assertEquals(NexusProtocolV1.PACKET_TYPE_INPUT_STATE, buf.get(5))
        assertEquals(42, buf.getInt(16))
        assertEquals(4353, buf.getShort(28).toInt() and 0xFFFF)
        assertEquals(-16384, buf.getShort(34).toInt())
        assertEquals(24576, buf.getShort(36).toInt())

        val expectedCrc = Crc16Ccitt.compute(buf, 42)
        val actualCrc = buf.getShort(42).toInt() and 0xFFFF
        assertEquals(expectedCrc, actualCrc)
    }

    @Test
    fun heartbeatPong_roundTripParsesCorrectly() {
        val buf = ByteBuffer.allocate(NexusProtocolV1.HEARTBEAT_PONG_PACKET_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        buf.putInt(NexusProtocolV1.MAGIC_VALUE)
        buf.put(NexusProtocolV1.PROTOCOL_VERSION)
        buf.put(NexusProtocolV1.PACKET_TYPE_HEARTBEAT_PONG)
        buf.putShort(0)
        buf.putLong(9999L)
        buf.putInt(7)
        buf.putLong(555555L)
        buf.putLong(666666L)
        val crc = Crc16Ccitt.compute(buf, 36)
        buf.putShort(crc.toShort())

        val parsed = NexusProtocolV1.tryReadHeartbeatPong(buf.array(), NexusProtocolV1.HEARTBEAT_PONG_PACKET_SIZE)
        assertNotNull(parsed)
        assertEquals(9999L, parsed!!.sessionToken)
        assertEquals(7, parsed.sequenceNumber)
        assertEquals(555555L, parsed.echoedClientTimestampUs)
        assertEquals(666666L, parsed.serverTimestampUs)
    }

    @Test
    fun rumbleFeedback_parsesLargeAndSmallMotors() {
        val buf = ByteBuffer.allocate(NexusProtocolV1.RUMBLE_FEEDBACK_PACKET_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        buf.putInt(NexusProtocolV1.MAGIC_VALUE)
        buf.put(NexusProtocolV1.PROTOCOL_VERSION)
        buf.put(NexusProtocolV1.PACKET_TYPE_RUMBLE_FEEDBACK)
        buf.putShort(0)
        buf.putLong(4444L)
        buf.putInt(3)
        buf.putLong(1111L)
        buf.put(200.toByte())
        buf.put(75.toByte())
        val crc = Crc16Ccitt.compute(buf, 30)
        buf.putShort(crc.toShort())

        val rumble = NexusProtocolV1.tryReadRumbleFeedback(buf.array(), NexusProtocolV1.RUMBLE_FEEDBACK_PACKET_SIZE)
        assertNotNull(rumble)
        assertEquals(4444L, rumble!!.sessionToken)
        assertEquals(200, rumble.largeMotor)
        assertEquals(75, rumble.smallMotor)
    }

    @Test
    fun sensitivityEngine_appliesDeadZoneCurveAndInversion() {
        val cfg = StickSensitivityConfig(
            sensitivityX = 1.0f,
            sensitivityY = 1.0f,
            deadZone = 0.20f,
            outerDeadZone = 0.0f,
            curveType = ResponseCurveType.EXPONENTIAL,
            invertX = true
        )
        val insideDz = SensitivityEngine.processStick(0.15f, 0f, cfg)
        assertEquals(0f, insideDz.first, 0.0001f)

        val deflected = SensitivityEngine.processStick(0.60f, 0f, cfg)
        assertTrue(deflected.first < 0f) // Inverted X
        assertEquals(-0.25f, deflected.first, 0.005f) // (0.6-0.2)/0.8 = 0.5 -> 0.5^2 = 0.25 -> inverted -0.25
    }
}

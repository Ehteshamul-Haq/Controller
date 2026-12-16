package com.nexuscontroller.app

import com.google.zxing.BarcodeFormat
import com.google.zxing.BinaryBitmap
import com.google.zxing.MultiFormatReader
import com.google.zxing.RGBLuminanceSource
import com.google.zxing.common.HybridBinarizer
import com.google.zxing.qrcode.QRCodeWriter
import com.nexuscontroller.app.network.QrParseResult
import com.nexuscontroller.app.network.QrPairingParser
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class QrPairingParserTest {
    @Test
    fun parse_validQrPayload_succeedsAndOrdersPreferredIpFirst() {
        val raw = """
            {
              "magic": "CODESPECTER_QR_PAIR",
              "v": 1,
              "product": "Controller",
              "hostId": "abc123",
              "machineName": "GAMING-RIG",
              "preferredIp": "192.168.1.105",
              "ips": ["192.168.56.1", "192.168.1.105"],
              "tcpPort": 42811,
              "udpPort": 42812,
              "qrToken": "AbCdEfGhIjKlMnOpQrStUvWxYz12",
              "expiresAtUtcMs": 2000000
            }
        """.trimIndent()

        val result = QrPairingParser.parse(raw, verifyExpiryAtUtcMs = 1500000L)
        assertTrue(result is QrParseResult.Valid)
        val valid = result as QrParseResult.Valid
        assertEquals("192.168.1.105", valid.payload.preferredIp)
        assertEquals(listOf("192.168.1.105", "192.168.56.1"), valid.payload.candidateIps())
        assertEquals(42811, valid.payload.tcpPort)
    }

    @Test
    fun parse_rejectsInvalidWrongMagicMissingTokenAndExpiredPayload() {
        assertTrue(QrPairingParser.parse("https://example.com") is QrParseResult.Invalid)
        assertTrue(QrPairingParser.parse("{\"magic\":\"OTHER\",\"v\":1}") is QrParseResult.Invalid)

        val missingToken = """
            {"magic":"CODESPECTER_QR_PAIR","v":1,"ips":["192.168.1.2"],"tcpPort":42811,"qrToken":""}
        """.trimIndent()
        assertTrue(QrPairingParser.parse(missingToken) is QrParseResult.Invalid)

        val expiredRaw = """
            {"magic":"CODESPECTER_QR_PAIR","v":1,"ips":["192.168.1.2"],"tcpPort":42811,"qrToken":"AbCdEfGh123456","expiresAtUtcMs":1000}
        """.trimIndent()
        val expiredResult = QrPairingParser.parse(expiredRaw, verifyExpiryAtUtcMs = 2000L)
        assertTrue(expiredResult is QrParseResult.Invalid)
        assertTrue((expiredResult as QrParseResult.Invalid).message.contains("expired", ignoreCase = true))
    }

    @Test
    fun zxingQrMatrix_roundTripsEncodedPayload() {
        val json = """
            {"magic":"CODESPECTER_QR_PAIR","v":1,"product":"Controller","hostId":"h1","machineName":"PC","preferredIp":"192.168.1.50","ips":["192.168.1.50"],"tcpPort":42811,"udpPort":42812,"qrToken":"SecureToken12345678","expiresAtUtcMs":9999999999}
        """.trimIndent()
        val matrix = QRCodeWriter().encode(json, BarcodeFormat.QR_CODE, 256, 256)
        val pixels = IntArray(256 * 256) { idx ->
            val x = idx % 256
            val y = idx / 256
            if (matrix.get(x, y)) 0xFF000000.toInt() else 0xFFFFFFFF.toInt()
        }
        val decoded = MultiFormatReader().decode(BinaryBitmap(HybridBinarizer(RGBLuminanceSource(256, 256, pixels)))).text
        val parsed = QrPairingParser.parse(decoded)
        assertTrue(parsed is QrParseResult.Valid)
        assertEquals("192.168.1.50", (parsed as QrParseResult.Valid).payload.preferredIp)
    }
}

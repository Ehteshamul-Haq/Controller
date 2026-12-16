package com.nexuscontroller.app.network

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Matrix
import android.media.ExifInterface
import android.net.Uri
import com.google.zxing.BarcodeFormat
import com.google.zxing.BinaryBitmap
import com.google.zxing.DecodeHintType
import com.google.zxing.LuminanceSource
import com.google.zxing.MultiFormatReader
import com.google.zxing.PlanarYUVLuminanceSource
import com.google.zxing.RGBLuminanceSource
import com.google.zxing.common.GlobalHistogramBinarizer
import com.google.zxing.common.HybridBinarizer
import org.json.JSONObject

data class QrPairingPayload(
    val product: String,
    val hostId: String,
    val machineName: String,
    val preferredIp: String,
    val ips: List<String>,
    val tcpPort: Int,
    val udpPort: Int,
    val qrToken: String,
    val expiresAtUtcMs: Long
) {
    fun candidateIps(): List<String> =
        (listOf(preferredIp) + ips).map { it.trim() }.filter { it.isNotBlank() }.distinct()

    fun isExpiredAt(utcNowMs: Long): Boolean = expiresAtUtcMs > 0L && utcNowMs > expiresAtUtcMs
}

sealed interface QrParseResult {
    data class Valid(val payload: QrPairingPayload) : QrParseResult
    data class Invalid(val message: String) : QrParseResult
}

object QrPairingParser {
    const val QR_MAGIC = "CODESPECTER_QR_PAIR"

    fun parse(rawText: String?, verifyExpiryAtUtcMs: Long? = null): QrParseResult {
        if (rawText.isNullOrBlank()) {
            return QrParseResult.Invalid("Empty QR code.")
        }
        return try {
            val json = JSONObject(rawText.trim())
            if (json.optString("magic") != QR_MAGIC) {
                return QrParseResult.Invalid("Not a valid CodeSpecter pairing QR code.")
            }
            val version = json.optInt("v", 0)
            if (version != 1) {
                return QrParseResult.Invalid("Unsupported QR pairing format (v$version).")
            }

            val qrToken = json.optString("qrToken", "").trim()
            if (qrToken.length < 8) {
                return QrParseResult.Invalid("QR code is missing a valid pairing token.")
            }

            val tcpPort = json.optInt("tcpPort", -1)
            val udpPort = json.optInt("udpPort", 42812)
            if (tcpPort !in 1..65535 || udpPort !in 1..65535) {
                return QrParseResult.Invalid("QR code contains invalid network ports.")
            }

            val preferredIp = json.optString("preferredIp", "").trim()
            val ipsArray = json.optJSONArray("ips")
            val ipList = mutableListOf<String>()
            if (ipsArray != null) {
                for (i in 0 until ipsArray.length()) {
                    val ip = ipsArray.optString(i, "").trim()
                    if (ip.isNotBlank()) ipList += ip
                }
            }
            if (ipList.isEmpty() && preferredIp.isNotBlank()) {
                ipList += preferredIp
            }
            if (ipList.isEmpty()) {
                return QrParseResult.Invalid("QR code does not contain any PC IP address.")
            }

            val expiresAtUtcMs = json.optLong("expiresAtUtcMs", 0L)
            if (verifyExpiryAtUtcMs != null && expiresAtUtcMs > 0L && verifyExpiryAtUtcMs > expiresAtUtcMs) {
                return QrParseResult.Invalid("QR pairing token has expired. Regenerate QR code on PC.")
            }

            QrParseResult.Valid(
                QrPairingPayload(
                    product = json.optString("product", "Controller"),
                    hostId = json.optString("hostId", ""),
                    machineName = json.optString("machineName", preferredIp.ifBlank { ipList.first() }),
                    preferredIp = preferredIp.ifBlank { ipList.first() },
                    ips = ipList.distinct(),
                    tcpPort = tcpPort,
                    udpPort = udpPort,
                    qrToken = qrToken,
                    expiresAtUtcMs = expiresAtUtcMs
                )
            )
        } catch (_: Exception) {
            QrParseResult.Invalid("Invalid QR code content. Scan the pairing QR generated on your PC.")
        }
    }
}

object QrImageDecoder {
    private val hints: Map<DecodeHintType, Any> = mapOf(
        DecodeHintType.POSSIBLE_FORMATS to listOf(BarcodeFormat.QR_CODE),
        DecodeHintType.TRY_HARDER to true,
        DecodeHintType.CHARACTER_SET to "UTF-8"
    )

    fun decodeFromUri(context: Context, uri: Uri): Result<String> = runCatching {
        val resolver = context.contentResolver
        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        resolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, bounds) }
            ?: error("Unable to open selected image.")

        val maxDim = maxOf(bounds.outWidth, bounds.outHeight)
        var sampleSize = 1
        while (maxDim / sampleSize > 1400) {
            sampleSize *= 2
        }

        val decodeOpts = BitmapFactory.Options().apply {
            inSampleSize = sampleSize
            inPreferredConfig = Bitmap.Config.ARGB_8888
        }
        val rawBitmap = resolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, decodeOpts) }
            ?: error("Could not read image pixels.")

        val oriented = applyExifRotation(context, uri, rawBitmap)
        try {
            decodeBitmap(oriented)
                ?: error("No QR code found in the selected image. Choose a clearer pairing QR image.")
        } finally {
            if (oriented !== rawBitmap) oriented.recycle()
            rawBitmap.recycle()
        }
    }

    fun decodeBitmap(bitmap: Bitmap): String? {
        val w = bitmap.width
        val h = bitmap.height
        if (w <= 0 || h <= 0) return null
        val pixels = IntArray(w * h)
        bitmap.getPixels(pixels, 0, w, 0, 0, w, h)
        return tryDecodeLuminance(RGBLuminanceSource(w, h, pixels))
    }

    fun decodeYuvPlane(yBytes: ByteArray, width: Int, height: Int): String? {
        if (yBytes.size < width * height || width <= 0 || height <= 0) return null
        val source = PlanarYUVLuminanceSource(yBytes, width, height, 0, 0, width, height, false)
        return tryDecodeLuminance(source)
    }

    private fun tryDecodeLuminance(source: LuminanceSource): String? {
        val reader = MultiFormatReader().apply { setHints(hints) }
        val candidates = listOf(
            BinaryBitmap(HybridBinarizer(source)),
            BinaryBitmap(GlobalHistogramBinarizer(source)),
            BinaryBitmap(HybridBinarizer(source.invert()))
        )
        for (bmp in candidates) {
            try {
                val res = reader.decodeWithState(bmp)
                if (!res.text.isNullOrBlank()) return res.text
            } catch (_: Exception) {
            } finally {
                reader.reset()
            }
        }
        return null
    }

    private fun applyExifRotation(context: Context, uri: Uri, src: Bitmap): Bitmap {
        return try {
            val orientation = context.contentResolver.openInputStream(uri)?.use { stream ->
                ExifInterface(stream).getAttributeInt(ExifInterface.TAG_ORIENTATION, ExifInterface.ORIENTATION_NORMAL)
            } ?: ExifInterface.ORIENTATION_NORMAL
            val degrees = when (orientation) {
                ExifInterface.ORIENTATION_ROTATE_90 -> 90f
                ExifInterface.ORIENTATION_ROTATE_180 -> 180f
                ExifInterface.ORIENTATION_ROTATE_270 -> 270f
                else -> 0f
            }
            if (degrees == 0f) src
            else Bitmap.createBitmap(src, 0, 0, src.width, src.height, Matrix().apply { postRotate(degrees) }, true)
        } catch (_: Exception) {
            src
        }
    }
}

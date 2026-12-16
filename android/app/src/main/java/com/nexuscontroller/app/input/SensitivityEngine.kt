package com.nexuscontroller.app.input

import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.sqrt

enum class ResponseCurveType {
    LINEAR,
    EXPONENTIAL,
    CUSTOM
}

enum class JoystickMode {
    FIXED,
    FLOATING
}

enum class SensitivityPreset {
    BALANCED,
    PRECISE,
    FAST,
    CUSTOM
}

data class StickSensitivityConfig(
    val sensitivityX: Float = 1.0f,
    val sensitivityY: Float = 1.0f,
    val deadZone: Float = 0.08f,
    val outerDeadZone: Float = 0.05f,
    val curveType: ResponseCurveType = ResponseCurveType.LINEAR,
    val customExponent: Float = 1.5f,
    val invertX: Boolean = false,
    val invertY: Boolean = false,
    val smoothing: Float = 0f,
    val mode: JoystickMode = JoystickMode.FIXED,
    val centerOffsetX: Float = 0f,
    val centerOffsetY: Float = 0f
) {
    companion object {
        fun fromPreset(preset: SensitivityPreset): StickSensitivityConfig = when (preset) {
            SensitivityPreset.PRECISE -> StickSensitivityConfig(
                sensitivityX = 0.85f,
                sensitivityY = 0.85f,
                deadZone = 0.06f,
                outerDeadZone = 0.04f,
                curveType = ResponseCurveType.EXPONENTIAL,
                customExponent = 1.85f,
                smoothing = 0.18f
            )
            SensitivityPreset.FAST -> StickSensitivityConfig(
                sensitivityX = 1.35f,
                sensitivityY = 1.35f,
                deadZone = 0.05f,
                outerDeadZone = 0.12f,
                curveType = ResponseCurveType.CUSTOM,
                customExponent = 0.72f,
                smoothing = 0f
            )
            else -> StickSensitivityConfig()
        }
    }
}

object SensitivityEngine {
    fun evaluateMagnitudeCurve(rawMagnitude: Float, config: StickSensitivityConfig): Float {
        val dz = config.deadZone.coerceIn(0f, 0.48f)
        val outerDz = config.outerDeadZone.coerceIn(0f, 0.40f)
        val maxActive = max(0.10f, 1.0f - outerDz)

        val clamped = rawMagnitude.coerceIn(0f, 1f)
        if (clamped <= dz) return 0f

        val normalized = ((clamped - dz) / max(0.01f, maxActive - dz)).coerceIn(0f, 1f)
        return when (config.curveType) {
            ResponseCurveType.LINEAR -> normalized
            ResponseCurveType.EXPONENTIAL -> normalized.pow(2.0f)
            ResponseCurveType.CUSTOM -> normalized.pow(config.customExponent.coerceIn(0.35f, 4.0f))
        }
    }

    fun processStick(
        rawX: Float,
        rawY: Float,
        config: StickSensitivityConfig,
        prevX: Float = 0f,
        prevY: Float = 0f
    ): Pair<Float, Float> {
        val calX = (rawX - config.centerOffsetX).coerceIn(-1f, 1f)
        val calY = (rawY - config.centerOffsetY).coerceIn(-1f, 1f)

        val magnitude = sqrt(calX * calX + calY * calY)
        val shapedMag = evaluateMagnitudeCurve(min(1f, magnitude), config)

        var outX = 0f
        var outY = 0f
        if (magnitude > 1e-5f && shapedMag > 0f) {
            val dirX = calX / magnitude
            val dirY = calY / magnitude
            outX = dirX * shapedMag * config.sensitivityX.coerceIn(0f, 2.0f)
            outY = dirY * shapedMag * config.sensitivityY.coerceIn(0f, 2.0f)
        }

        if (config.invertX) outX = -outX
        if (config.invertY) outY = -outY

        outX = outX.coerceIn(-1f, 1f)
        outY = outY.coerceIn(-1f, 1f)

        val smooth = config.smoothing.coerceIn(0f, 0.92f)
        if (smooth > 0f) {
            outX = prevX * smooth + outX * (1f - smooth)
            outY = prevY * smooth + outY * (1f - smooth)
        }

        return outX.coerceIn(-1f, 1f) to outY.coerceIn(-1f, 1f)
    }
}

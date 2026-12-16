package com.nexuscontroller.app.input

import android.content.Context
import android.os.Build
import android.os.CombinedVibration
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import kotlin.math.max
import kotlin.math.roundToInt

enum class HapticFeedbackKind {
    BUTTON,
    DPAD,
    UI,
    ANALOG_CLICK
}

data class HapticsSettings(
    val masterEnabled: Boolean = true,
    val intensity: Float = 0.85f,
    val buttonFeedback: Boolean = true,
    val dpadFeedback: Boolean = true,
    val uiFeedback: Boolean = false,
    val analogClickFeedback: Boolean = true,
    val customDurationMs: Int = 18,
    val pcRumbleEnabled: Boolean = true
)

class HapticsEngine(context: Context) {
    private val vibratorManager: VibratorManager? =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            context.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager
        } else {
            null
        }

    @Suppress("DEPRECATION")
    private val primaryVibrator: Vibrator? =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            vibratorManager?.defaultVibrator
        } else {
            context.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
        }

    val hasHardwareVibrator: Boolean = primaryVibrator?.hasVibrator() == true
    val hasAmplitudeControl: Boolean = primaryVibrator?.hasAmplitudeControl() == true
    val actuatorCount: Int =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            vibratorManager?.vibratorIds?.size ?: if (hasHardwareVibrator) 1 else 0
        } else {
            if (hasHardwareVibrator) 1 else 0
        }

    @Volatile
    var settings: HapticsSettings = HapticsSettings()

    fun triggerControlFeedback(kind: HapticFeedbackKind) {
        val cfg = settings
        if (!hasHardwareVibrator || !cfg.masterEnabled) return

        val enabled = when (kind) {
            HapticFeedbackKind.BUTTON -> cfg.buttonFeedback
            HapticFeedbackKind.DPAD -> cfg.dpadFeedback
            HapticFeedbackKind.UI -> cfg.uiFeedback
            HapticFeedbackKind.ANALOG_CLICK -> cfg.analogClickFeedback
        }
        if (!enabled) return

        val durationMs = cfg.customDurationMs.coerceIn(6, 120).toLong()
        val amp = (cfg.intensity.coerceIn(0.05f, 1f) * 255f).roundToInt().coerceIn(1, 255)
        vibrateOneShot(durationMs, amp)
    }

    fun testVibration() {
        val cfg = settings
        if (!hasHardwareVibrator || !cfg.masterEnabled) return
        val amp = (cfg.intensity.coerceIn(0.1f, 1f) * 255f).roundToInt().coerceIn(1, 255)
        vibrateOneShot(max(35L, cfg.customDurationMs.toLong()), amp)
    }

    /**
     * Applies real PC-to-Android Xbox 360 rumble motor intensities (0..255 each).
     * Stops immediately when both motors are 0.
     */
    fun applyPcRumble(largeMotor: Int, smallMotor: Int) {
        val cfg = settings
        if (!hasHardwareVibrator || !cfg.masterEnabled || !cfg.pcRumbleEnabled) {
            stopAll()
            return
        }

        val left = largeMotor.coerceIn(0, 255)
        val right = smallMotor.coerceIn(0, 255)
        if (left == 0 && right == 0) {
            stopAll()
            return
        }

        val scale = cfg.intensity.coerceIn(0f, 1f)
        val scaledLeft = (left * scale).roundToInt().coerceIn(0, 255)
        val scaledRight = (right * scale).roundToInt().coerceIn(0, 255)

        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S && vibratorManager != null) {
                val ids = vibratorManager.vibratorIds
                if (ids.size >= 2) {
                    val parallel = CombinedVibration.startParallel()
                        .addVibrator(ids[0], VibrationEffect.createOneShot(260L, scaledLeft.coerceAtLeast(1)))
                        .addVibrator(ids[1], VibrationEffect.createOneShot(260L, scaledRight.coerceAtLeast(1)))
                        .combine()
                    vibratorManager.vibrate(parallel)
                    return
                }
            }

            // Single actuator phone: blend heavy (70%) + light (30%) motors safely
            val combinedAmp = max(scaledLeft, (scaledLeft * 0.65f + scaledRight * 0.35f).roundToInt()).coerceIn(1, 255)
            vibrateOneShot(260L, combinedAmp)
        } catch (_: Exception) {
        }
    }

    fun stopAll() {
        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S && vibratorManager != null) {
                vibratorManager.cancel()
            } else {
                primaryVibrator?.cancel()
            }
        } catch (_: Exception) {
        }
    }

    private fun vibrateOneShot(durationMs: Long, amplitude: Int) {
        val vib = primaryVibrator ?: return
        try {
            val effect = if (hasAmplitudeControl) {
                VibrationEffect.createOneShot(durationMs, amplitude)
            } else {
                VibrationEffect.createOneShot(durationMs, VibrationEffect.DEFAULT_AMPLITUDE)
            }
            vib.vibrate(effect)
        } catch (_: Exception) {
        }
    }
}

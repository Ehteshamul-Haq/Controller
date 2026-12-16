package com.nexuscontroller.app.input

import java.util.concurrent.atomic.AtomicInteger
import java.util.concurrent.atomic.AtomicReference
import kotlin.math.roundToInt

data class ControllerSnapshot(
    val buttonsMask: Int = 0,
    val leftTrigger: Float = 0f,
    val rightTrigger: Float = 0f,
    val leftStickX: Float = 0f,
    val leftStickY: Float = 0f,
    val rightStickX: Float = 0f,
    val rightStickY: Float = 0f
) {
    fun leftTriggerU16(): Int = (leftTrigger.coerceIn(0f, 1f) * 65535f).roundToInt()
    fun rightTriggerU16(): Int = (rightTrigger.coerceIn(0f, 1f) * 65535f).roundToInt()
    fun leftStickXShort(): Short = normToShort(leftStickX)
    fun leftStickYShort(): Short = normToShort(leftStickY)
    fun rightStickXShort(): Short = normToShort(rightStickX)
    fun rightStickYShort(): Short = normToShort(rightStickY)

    private fun normToShort(v: Float): Short {
        val clamped = v.coerceIn(-1f, 1f)
        return (clamped * 32767f).roundToInt().coerceIn(-32768, 32767).toShort()
    }
}

/**
 * Lock-free holder updated on UI touch gestures and sampled by the IO network loop.
 */
class ControllerInputState {
    private val activeButtons = AtomicInteger(0)
    private val leftStick = AtomicReference(0f to 0f)
    private val rightStick = AtomicReference(0f to 0f)
    private val triggers = AtomicReference(0f to 0f)

    fun setButton(buttonBit: Int, pressed: Boolean) {
        while (true) {
            val current = activeButtons.get()
            val next = if (pressed) current or buttonBit else current and buttonBit.inv()
            if (activeButtons.compareAndSet(current, next)) break
        }
    }

    fun setLeftStick(x: Float, y: Float) {
        leftStick.set(x.coerceIn(-1f, 1f) to y.coerceIn(-1f, 1f))
    }

    fun setRightStick(x: Float, y: Float) {
        rightStick.set(x.coerceIn(-1f, 1f) to y.coerceIn(-1f, 1f))
    }

    fun setLeftTrigger(value: Float) {
        while (true) {
            val cur = triggers.get()
            if (triggers.compareAndSet(cur, value.coerceIn(0f, 1f) to cur.second)) break
        }
    }

    fun setRightTrigger(value: Float) {
        while (true) {
            val cur = triggers.get()
            if (triggers.compareAndSet(cur, cur.first to value.coerceIn(0f, 1f))) break
        }
    }

    fun resetAll() {
        activeButtons.set(0)
        leftStick.set(0f to 0f)
        rightStick.set(0f to 0f)
        triggers.set(0f to 0f)
    }

    fun snapshot(): ControllerSnapshot {
        val (lx, ly) = leftStick.get()
        val (rx, ry) = rightStick.get()
        val (lt, rt) = triggers.get()
        return ControllerSnapshot(
            buttonsMask = activeButtons.get(),
            leftTrigger = lt,
            rightTrigger = rt,
            leftStickX = lx,
            leftStickY = ly,
            rightStickX = rx,
            rightStickY = ry
        )
    }
}

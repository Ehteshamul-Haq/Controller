package com.nexuscontroller.app.ui.components

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.nexuscontroller.app.data.ButtonShapeOption
import com.nexuscontroller.app.data.LayoutCustomization
import com.nexuscontroller.app.input.ControllerInputState
import com.nexuscontroller.app.input.HapticFeedbackKind
import com.nexuscontroller.app.input.HapticsEngine
import com.nexuscontroller.app.input.JoystickMode
import com.nexuscontroller.app.input.SensitivityEngine
import com.nexuscontroller.app.input.StickSensitivityConfig
import com.nexuscontroller.app.protocol.ControllerButtons
import com.nexuscontroller.app.ui.theme.LocalControllerPalette
import com.nexuscontroller.app.ui.theme.ThemeRegistry
import kotlin.math.hypot
import kotlin.math.roundToInt

object GamepadControlIds {
    const val WHOLE_PAD = "whole_pad"
    val allSelectableControls: List<Pair<String, String>> = listOf(
        WHOLE_PAD to "Whole Pad",
        "lt" to "LT Trigger",
        "lb" to "LB Bumper",
        "rt" to "RT Trigger",
        "rb" to "RB Bumper",
        "back" to "Back Button",
        "guide" to "Home / Guide",
        "start" to "Start Button",
        "left_stick" to "Left Analog",
        "l3" to "L3 Click",
        "dpad" to "D-Pad",
        "right_stick" to "Right Analog",
        "r3" to "R3 Click",
        "btn_y" to "Y Button",
        "btn_x" to "X Button",
        "btn_b" to "B Button",
        "btn_a" to "A Button"
    )
}

@Composable
fun AnalogStickPad(
    modifier: Modifier = Modifier,
    size: Dp = 148.dp,
    accentColor: Color,
    mode: JoystickMode = JoystickMode.FIXED,
    enabled: Boolean = true,
    onStickMoved: (x: Float, y: Float) -> Unit
) {
    val palette = LocalControllerPalette.current
    var knobOffset by remember { mutableStateOf(Offset.Zero) }
    var originShift by remember { mutableStateOf(Offset.Zero) }
    var isPressed by remember { mutableStateOf(false) }

    Canvas(
        modifier = modifier
            .size(size)
            .then(
                if (enabled) {
                    Modifier.pointerInput(mode) {
                        awaitEachGesture {
                            val down = awaitFirstDown(requireUnconsumed = false)
                            isPressed = true
                            val boxCenter = Offset(this.size.width / 2f, this.size.height / 2f)
                            val maxRadius = (this.size.width / 2f) * 0.72f
                            val activeCenter = if (mode == JoystickMode.FLOATING) down.position else boxCenter
                            originShift = if (mode == JoystickMode.FLOATING) down.position - boxCenter else Offset.Zero

                            fun updateFrom(pos: Offset) {
                                val dx = pos.x - activeCenter.x
                                val dy = pos.y - activeCenter.y
                                val dist = hypot(dx, dy)
                                val clamped = if (dist > maxRadius && dist > 0f) {
                                    Offset(dx / dist * maxRadius, dy / dist * maxRadius)
                                } else {
                                    Offset(dx, dy)
                                }
                                knobOffset = clamped
                                val normX = (clamped.x / maxRadius).coerceIn(-1f, 1f)
                                val normY = (-clamped.y / maxRadius).coerceIn(-1f, 1f)
                                onStickMoved(normX, normY)
                            }

                            updateFrom(down.position)
                            do {
                                val event = awaitPointerEvent(PointerEventPass.Main)
                                val change = event.changes.firstOrNull { it.id == down.id }
                                if (change == null || !change.pressed) break
                                updateFrom(change.position)
                                change.consume()
                            } while (true)

                            isPressed = false
                            originShift = Offset.Zero
                            knobOffset = Offset.Zero
                            onStickMoved(0f, 0f)
                        }
                    }
                } else {
                    Modifier
                }
            )
    ) {
        val radius = this.size.minDimension / 2f
        val center = Offset(this.size.width / 2f, this.size.height / 2f) + originShift

        drawCircle(color = palette.bgCard, radius = radius, center = center)
        drawCircle(
            color = if (isPressed) accentColor else palette.borderSubtle,
            radius = radius - 2f,
            center = center,
            style = Stroke(width = 3f)
        )

        val knobRadius = radius * 0.36f
        val knobCenter = center + knobOffset
        drawCircle(
            color = if (isPressed) accentColor.copy(alpha = 0.35f) else palette.bgElevated,
            radius = knobRadius,
            center = knobCenter
        )
        drawCircle(
            color = accentColor,
            radius = knobRadius,
            center = knobCenter,
            style = Stroke(width = 3.5f)
        )
    }
}

@Composable
fun HoldControlButton(
    label: String,
    modifier: Modifier = Modifier,
    shape: Shape = CircleShape,
    baseColor: Color,
    accentColor: Color,
    opacity: Float = 0.92f,
    interactive: Boolean = true,
    onPressChanged: (Boolean) -> Unit
) {
    val palette = LocalControllerPalette.current
    var pressed by remember { mutableStateOf(false) }

    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .alpha(opacity.coerceIn(0f, 1f))
            .clip(shape)
            .background(if (pressed) accentColor else baseColor)
            .border(
                width = 1.5.dp,
                color = if (pressed) accentColor else palette.borderSubtle,
                shape = shape
            )
            .then(
                if (interactive) {
                    Modifier.pointerInput(label) {
                        awaitEachGesture {
                            val down = awaitFirstDown(requireUnconsumed = false)
                            pressed = true
                            onPressChanged(true)
                            do {
                                val event = awaitPointerEvent(PointerEventPass.Main)
                                val change = event.changes.firstOrNull { it.id == down.id }
                                if (change == null || !change.pressed) break
                                change.consume()
                            } while (true)
                            pressed = false
                            onPressChanged(false)
                        }
                    }
                } else {
                    Modifier
                }
            )
    ) {
        Text(
            text = label,
            color = if (pressed) ThemeRegistry.contrastOn(accentColor) else palette.textPrimary,
            fontSize = 14.sp,
            fontWeight = FontWeight.Bold
        )
    }
}

@Composable
private fun EditableControlSlot(
    controlId: String,
    layout: LayoutCustomization,
    editMode: Boolean,
    selectedControlId: String,
    moveEnabled: Boolean,
    onControlSelected: (String) -> Unit,
    onControlDragged: (String, Float, Float) -> Unit,
    content: @Composable (effectiveOpacity: Float, effectiveScale: Float) -> Unit
) {
    val cfg = layout.controlFor(controlId)
    if (!cfg.visible && !editMode) return

    val isSelected = editMode && selectedControlId == controlId
    val palette = LocalControllerPalette.current
    val effectiveOpacity = if (!cfg.visible && editMode) 0.25f else (layout.buttonOpacity * cfg.opacity).coerceIn(0f, 1f)

    Box(
        modifier = Modifier
            .offset { IntOffset(cfg.dx.roundToInt(), cfg.dy.roundToInt()) }
            .then(
                if (isSelected) {
                    Modifier
                        .border(2.dp, palette.accentBright, RoundedCornerShape(12.dp))
                        .padding(2.dp)
                } else {
                    Modifier
                }
            )
            .then(
                if (editMode) {
                    Modifier.pointerInput(controlId, moveEnabled, selectedControlId) {
                        if (moveEnabled && selectedControlId == controlId) {
                            detectDragGestures { change, dragAmount ->
                                change.consume()
                                onControlDragged(controlId, dragAmount.x, dragAmount.y)
                            }
                        } else {
                            awaitEachGesture {
                                awaitFirstDown(requireUnconsumed = false)
                                onControlSelected(controlId)
                            }
                        }
                    }
                } else {
                    Modifier
                }
            )
    ) {
        content(effectiveOpacity, cfg.scale)
    }
}

@Composable
fun XboxGamepadLayout(
    inputState: ControllerInputState,
    hapticsEngine: HapticsEngine? = null,
    layout: LayoutCustomization = LayoutCustomization(),
    leftStickMode: JoystickMode = JoystickMode.FIXED,
    rightStickMode: JoystickMode = JoystickMode.FIXED,
    editMode: Boolean = false,
    selectedControlId: String = GamepadControlIds.WHOLE_PAD,
    moveEnabled: Boolean = false,
    onControlSelected: (String) -> Unit = {},
    onControlDragged: (controlId: String, deltaX: Float, deltaY: Float) -> Unit = { _, _, _ -> },
    modifier: Modifier = Modifier
) {
    val palette = LocalControllerPalette.current
    val buttonBg = ThemeRegistry.parseColorSafe(layout.buttonColorHex, palette.bgCard)
    val stickAccent = ThemeRegistry.parseColorSafe(layout.stickColorHex, palette.accentBright)
    val bgOverride = ThemeRegistry.parseColorSafe(layout.backgroundHex, palette.bgPrimary)

    val faceShape: Shape = when (layout.buttonShape) {
        ButtonShapeOption.CIRCLE -> CircleShape
        ButtonShapeOption.ROUNDED -> RoundedCornerShape(14.dp)
        ButtonShapeOption.PILL -> RoundedCornerShape(24.dp)
    }

    val btnScale = layout.buttonScale.coerceIn(0.65f, 1.45f)
    val stickBaseDp = 138f * layout.stickScale.coerceIn(0.65f, 1.45f)

    Box(
        modifier = modifier
            .fillMaxSize()
            .background(bgOverride)
            .then(
                // In edit mode, when Move is checked, allow dragging the selected control cleanly anywhere on the pad
                if (editMode && moveEnabled && selectedControlId != GamepadControlIds.WHOLE_PAD) {
                    Modifier.pointerInput(selectedControlId, moveEnabled) {
                        detectDragGestures { change, dragAmount ->
                            change.consume()
                            onControlDragged(selectedControlId, dragAmount.x, dragAmount.y)
                        }
                    }
                } else {
                    Modifier
                }
            )
    ) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .alpha(layout.layoutOpacity.coerceIn(0f, 1f))
                .padding(horizontal = 14.dp, vertical = 8.dp),
            verticalArrangement = Arrangement.SpaceBetween
        ) {
            // Top row: LT/LB -- BACK/GUIDE/START -- RB/RT
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    EditableControlSlot("lt", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                        HoldControlButton(
                            label = "LT", shape = RoundedCornerShape(12.dp), baseColor = buttonBg,
                            accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                            modifier = Modifier.size(width = (74f * btnScale * sc).dp, height = (38f * btnScale * sc).dp)
                        ) { pressed ->
                            if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                            inputState.setLeftTrigger(if (pressed) 1f else 0f)
                        }
                    }

                    EditableControlSlot("lb", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                        HoldControlButton(
                            label = "LB", shape = RoundedCornerShape(12.dp), baseColor = buttonBg,
                            accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                            modifier = Modifier.size(width = (64f * btnScale * sc).dp, height = (38f * btnScale * sc).dp)
                        ) { pressed ->
                            if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                            inputState.setButton(ControllerButtons.LEFT_SHOULDER, pressed)
                        }
                    }
                }

                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    EditableControlSlot("back", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                        HoldControlButton(
                            label = "BACK", shape = RoundedCornerShape(14.dp), baseColor = buttonBg,
                            accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                            modifier = Modifier.size(width = (60f * sc).dp, height = (34f * sc).dp)
                        ) { pressed ->
                            if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                            inputState.setButton(ControllerButtons.BACK, pressed)
                        }
                    }

                    EditableControlSlot("guide", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                        HoldControlButton(
                            label = "◎", shape = CircleShape, baseColor = buttonBg,
                            accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                            modifier = Modifier.size((38f * sc).dp)
                        ) { pressed ->
                            if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                            inputState.setButton(ControllerButtons.GUIDE, pressed)
                        }
                    }

                    EditableControlSlot("start", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                        HoldControlButton(
                            label = "START", shape = RoundedCornerShape(14.dp), baseColor = buttonBg,
                            accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                            modifier = Modifier.size(width = (62f * sc).dp, height = (34f * sc).dp)
                        ) { pressed ->
                            if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                            inputState.setButton(ControllerButtons.START, pressed)
                        }
                    }
                }

                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    EditableControlSlot("rb", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                        HoldControlButton(
                            label = "RB", shape = RoundedCornerShape(12.dp), baseColor = buttonBg,
                            accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                            modifier = Modifier.size(width = (64f * btnScale * sc).dp, height = (38f * btnScale * sc).dp)
                        ) { pressed ->
                            if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                            inputState.setButton(ControllerButtons.RIGHT_SHOULDER, pressed)
                        }
                    }

                    EditableControlSlot("rt", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                        HoldControlButton(
                            label = "RT", shape = RoundedCornerShape(12.dp), baseColor = buttonBg,
                            accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                            modifier = Modifier.size(width = (74f * btnScale * sc).dp, height = (38f * btnScale * sc).dp)
                        ) { pressed ->
                            if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                            inputState.setRightTrigger(if (pressed) 1f else 0f)
                        }
                    }
                }
            }

            // Main play area: Left Stick + L3 + D-Pad  |  Right Stick + R3 + ABXY
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .weight(1f),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        EditableControlSlot("left_stick", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                            Box(Modifier.alpha(op)) {
                                AnalogStickPad(
                                    size = (stickBaseDp * sc).dp,
                                    accentColor = stickAccent,
                                    mode = leftStickMode,
                                    enabled = !editMode
                                ) { x, y -> inputState.setLeftStick(x, y) }
                            }
                        }
                        Spacer(Modifier.height(6.dp))
                        EditableControlSlot("l3", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                            HoldControlButton(
                                label = "L3", shape = RoundedCornerShape(10.dp), baseColor = buttonBg,
                                accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                                modifier = Modifier.size(width = (48f * sc).dp, height = (28f * sc).dp)
                            ) { pressed ->
                                if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.ANALOG_CLICK)
                                inputState.setButton(ControllerButtons.LEFT_THUMB, pressed)
                            }
                        }
                    }

                    EditableControlSlot("dpad", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                        val dpadSz = (46f * btnScale * sc).dp
                        Column(horizontalAlignment = Alignment.CenterHorizontally) {
                            HoldControlButton(
                                label = "▲", shape = RoundedCornerShape(10.dp), baseColor = buttonBg,
                                accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                                modifier = Modifier.size(dpadSz)
                            ) { pressed ->
                                if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.DPAD)
                                inputState.setButton(ControllerButtons.DPAD_UP, pressed)
                            }
                            Row(horizontalArrangement = Arrangement.spacedBy((26f * btnScale * sc).dp)) {
                                HoldControlButton(
                                    label = "◀", shape = RoundedCornerShape(10.dp), baseColor = buttonBg,
                                    accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                                    modifier = Modifier.size(dpadSz)
                                ) { pressed ->
                                    if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.DPAD)
                                    inputState.setButton(ControllerButtons.DPAD_LEFT, pressed)
                                }
                                HoldControlButton(
                                    label = "▶", shape = RoundedCornerShape(10.dp), baseColor = buttonBg,
                                    accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                                    modifier = Modifier.size(dpadSz)
                                ) { pressed ->
                                    if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.DPAD)
                                    inputState.setButton(ControllerButtons.DPAD_RIGHT, pressed)
                                }
                            }
                            HoldControlButton(
                                label = "▼", shape = RoundedCornerShape(10.dp), baseColor = buttonBg,
                                accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                                modifier = Modifier.size(dpadSz)
                            ) { pressed ->
                                if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.DPAD)
                                inputState.setButton(ControllerButtons.DPAD_DOWN, pressed)
                            }
                        }
                    }
                }

                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        EditableControlSlot("right_stick", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                            Box(Modifier.alpha(op)) {
                                AnalogStickPad(
                                    size = (stickBaseDp * 0.94f * sc).dp,
                                    accentColor = stickAccent,
                                    mode = rightStickMode,
                                    enabled = !editMode
                                ) { x, y -> inputState.setRightStick(x, y) }
                            }
                        }
                        Spacer(Modifier.height(6.dp))
                        EditableControlSlot("r3", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                            HoldControlButton(
                                label = "R3", shape = RoundedCornerShape(10.dp), baseColor = buttonBg,
                                accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                                modifier = Modifier.size(width = (48f * sc).dp, height = (28f * sc).dp)
                            ) { pressed ->
                                if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.ANALOG_CLICK)
                                inputState.setButton(ControllerButtons.RIGHT_THUMB, pressed)
                            }
                        }
                    }

                    // Individual A, B, X, Y slots so each face button can be selected & moved independently!
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        EditableControlSlot("btn_y", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                            HoldControlButton(
                                label = "Y", shape = faceShape, baseColor = buttonBg,
                                accentColor = Color(0xFFFACC15), opacity = op, interactive = !editMode,
                                modifier = Modifier.size((52f * btnScale * sc).dp)
                            ) { pressed ->
                                if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                                inputState.setButton(ControllerButtons.Y, pressed)
                            }
                        }
                        Row(horizontalArrangement = Arrangement.spacedBy((28f * btnScale).dp)) {
                            EditableControlSlot("btn_x", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                                HoldControlButton(
                                    label = "X", shape = faceShape, baseColor = buttonBg,
                                    accentColor = Color(0xFF60A5FA), opacity = op, interactive = !editMode,
                                    modifier = Modifier.size((52f * btnScale * sc).dp)
                                ) { pressed ->
                                    if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                                    inputState.setButton(ControllerButtons.X, pressed)
                                }
                            }
                            EditableControlSlot("btn_b", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                                HoldControlButton(
                                    label = "B", shape = faceShape, baseColor = buttonBg,
                                    accentColor = Color(0xFFF87171), opacity = op, interactive = !editMode,
                                    modifier = Modifier.size((52f * btnScale * sc).dp)
                                ) { pressed ->
                                    if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                                    inputState.setButton(ControllerButtons.B, pressed)
                                }
                            }
                        }
                        EditableControlSlot("btn_a", layout, editMode, selectedControlId, moveEnabled, onControlSelected, onControlDragged) { op, sc ->
                            HoldControlButton(
                                label = "A", shape = faceShape, baseColor = buttonBg,
                                accentColor = palette.accentBright, opacity = op, interactive = !editMode,
                                modifier = Modifier.size((52f * btnScale * sc).dp)
                            ) { pressed ->
                                if (pressed) hapticsEngine?.triggerControlFeedback(HapticFeedbackKind.BUTTON)
                                inputState.setButton(ControllerButtons.A, pressed)
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
fun SensitivityCurvePreviewCanvas(
    config: StickSensitivityConfig,
    modifier: Modifier = Modifier
) {
    val palette = LocalControllerPalette.current
    Canvas(
        modifier = modifier
            .fillMaxWidth()
            .height(180.dp)
            .clip(RoundedCornerShape(12.dp))
            .background(palette.bgCard)
            .border(1.dp, palette.borderSubtle, RoundedCornerShape(12.dp))
    ) {
        val w = size.width
        val h = size.height
        val gridColor = palette.borderSubtle

        for (i in 1..3) {
            val x = w * i / 4f
            val y = h * i / 4f
            drawLine(gridColor, Offset(x, 0f), Offset(x, h), strokeWidth = 1f)
            drawLine(gridColor, Offset(0f, y), Offset(w, y), strokeWidth = 1f)
        }

        drawLine(
            color = palette.textMuted.copy(alpha = 0.45f),
            start = Offset(0f, h),
            end = Offset(w, 0f),
            strokeWidth = 2f,
            pathEffect = PathEffect.dashPathEffect(floatArrayOf(10f, 8f), 0f)
        )

        val dzW = config.deadZone.coerceIn(0f, 0.48f) * w
        if (dzW > 0f) {
            drawRect(color = Color(0xFFF59E0B).copy(alpha = 0.14f), size = androidx.compose.ui.geometry.Size(dzW, h))
        }

        val path = Path()
        val steps = 60
        val avgSens = ((config.sensitivityX + config.sensitivityY) * 0.5f).coerceIn(0f, 2f)
        for (i in 0..steps) {
            val xNorm = i / steps.toFloat()
            val yMag = SensitivityEngine.evaluateMagnitudeCurve(xNorm, config)
            val yNorm = (yMag * avgSens).coerceIn(0f, 1f)
            val px = xNorm * w
            val py = h - yNorm * h
            if (i == 0) path.moveTo(px, py) else path.lineTo(px, py)
        }
        drawPath(path, color = palette.accentBright, style = Stroke(width = 4.5f))
    }
}

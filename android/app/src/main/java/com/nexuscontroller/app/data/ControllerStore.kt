package com.nexuscontroller.app.data

import android.content.Context
import com.nexuscontroller.app.input.HapticsSettings
import com.nexuscontroller.app.input.JoystickMode
import com.nexuscontroller.app.input.ResponseCurveType
import com.nexuscontroller.app.input.SensitivityPreset
import com.nexuscontroller.app.input.StickSensitivityConfig
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.UUID

enum class ButtonShapeOption {
    CIRCLE,
    ROUNDED,
    PILL
}

enum class GamepadHudMode(val label: String) {
    HIDDEN("Clean (No Exit Overlay — Double-Back to Exit)"),
    MINIMAL_PILL("Floating Pill (Below Top Row)"),
    COMPACT_BAR("Compact Top Bar")
}

object AppLinks {
    const val WEBSITE_HOME_URL = "https://controller.codespecters.com"
    const val WINDOWS_WEB_GUIDE_URL = "https://controller.codespecters.com/windows"
    const val GITHUB_REPO_URL = "https://github.com/Ehteshamul-Haq/Controller"
    const val GITHUB_RELEASES_URL = "https://github.com/Ehteshamul-Haq/Controller/releases/latest"
    const val WINDOWS_INSTALLER_DOWNLOAD_URL = "https://github.com/Ehteshamul-Haq/Controller/releases/latest/download/ControllerSetup.exe"
    const val DEFAULT_VIDEO_TUTORIAL_URL = "https://github.com/Ehteshamul-Haq/Controller#video-tutorial"
}

data class AppSettingsState(
    val transmitHz: Int = 120,
    val hudMode: GamepadHudMode = GamepadHudMode.HIDDEN,
    val immersiveFullscreen: Boolean = true,
    val keepScreenOn: Boolean = true,
    val autoReconnect: Boolean = true,
    val hasCompletedOnboarding: Boolean = false,
    val videoTutorialUrl: String = AppLinks.DEFAULT_VIDEO_TUTORIAL_URL
)

data class ControlCustomization(
    val dx: Float = 0f,
    val dy: Float = 0f,
    val opacity: Float = 1.0f,
    val scale: Float = 1.0f,
    val visible: Boolean = true
)

data class LayoutCustomization(
    val id: String = "default-xbox",
    val name: String = "Standard Xbox",
    val buttonColorHex: String = "#12171F",
    val buttonOpacity: Float = 0.92f,
    val buttonScale: Float = 1.0f,
    val buttonShape: ButtonShapeOption = ButtonShapeOption.CIRCLE,
    val stickScale: Float = 1.0f,
    val stickColorHex: String = "#4ADE80",
    val backgroundHex: String = "#090C10",
    val layoutOpacity: Float = 1.0f,
    val controls: Map<String, ControlCustomization> = emptyMap()
) {
    fun controlFor(id: String): ControlCustomization = controls[id] ?: ControlCustomization()
}

data class ControllerProfile(
    val id: String = UUID.randomUUID().toString(),
    val name: String = "Balanced (Default)",
    val leftStick: StickSensitivityConfig = StickSensitivityConfig(),
    val rightStick: StickSensitivityConfig = StickSensitivityConfig(),
    val haptics: HapticsSettings = HapticsSettings(),
    val layout: LayoutCustomization = LayoutCustomization(),
    val themeName: String = "Midnight",
    val customAccentHex: String = ""
)

class LocalControllerRepository(context: Context) {
    private val storeFile = File(context.filesDir, "controller_state_v1.json")

    data class PersistedState(
        val activeProfileId: String,
        val profiles: List<ControllerProfile>,
        val lastHostIp: String,
        val appSettings: AppSettingsState = AppSettingsState()
    )

    fun load(): PersistedState {
        try {
            if (storeFile.exists()) {
                val root = JSONObject(storeFile.readText())
                val activeId = root.optString("activeProfileId", "default-balanced")
                val lastIp = root.optString("lastHostIp", "192.168.1.")
                val settings = parseAppSettings(root.optJSONObject("appSettings"))
                val arr = root.optJSONArray("profiles")
                val list = mutableListOf<ControllerProfile>()
                if (arr != null) {
                    for (i in 0 until arr.length()) {
                        list += parseProfile(arr.getJSONObject(i))
                    }
                }
                if (list.isNotEmpty()) {
                    return PersistedState(activeId, list, lastIp, settings)
                }
            }
        } catch (_: Exception) {
        }

        val seeded = defaultProfiles()
        val initial = PersistedState("default-balanced", seeded, "192.168.1.", AppSettingsState())
        save(initial)
        return initial
    }

    fun save(state: PersistedState) {
        try {
            val root = JSONObject().apply {
                put("activeProfileId", state.activeProfileId)
                put("lastHostIp", state.lastHostIp)
                put("appSettings", JSONObject().apply {
                    put("transmitHz", state.appSettings.transmitHz)
                    put("hudMode", state.appSettings.hudMode.name)
                    put("immersiveFullscreen", state.appSettings.immersiveFullscreen)
                    put("keepScreenOn", state.appSettings.keepScreenOn)
                    put("autoReconnect", state.appSettings.autoReconnect)
                    put("hasCompletedOnboarding", state.appSettings.hasCompletedOnboarding)
                    put("videoTutorialUrl", state.appSettings.videoTutorialUrl)
                })
                put("profiles", JSONArray().apply {
                    state.profiles.forEach { put(serializeProfile(it)) }
                })
            }
            storeFile.writeText(root.toString(2))
        } catch (_: Exception) {
        }
    }

    fun exportProfileJson(profile: ControllerProfile): String = serializeProfile(profile).toString(2)

    fun importProfileJson(rawJson: String): ControllerProfile {
        val parsed = parseProfile(JSONObject(rawJson))
        return parsed.copy(id = UUID.randomUUID().toString())
    }

    private fun parseAppSettings(j: JSONObject?): AppSettingsState {
        if (j == null) return AppSettingsState()
        return AppSettingsState(
            transmitHz = j.optInt("transmitHz", 120).coerceIn(30, 120),
            hudMode = runCatching { GamepadHudMode.valueOf(j.optString("hudMode", "HIDDEN")) }
                .getOrDefault(GamepadHudMode.HIDDEN),
            immersiveFullscreen = j.optBoolean("immersiveFullscreen", true),
            keepScreenOn = j.optBoolean("keepScreenOn", true),
            autoReconnect = j.optBoolean("autoReconnect", true),
            hasCompletedOnboarding = j.optBoolean("hasCompletedOnboarding", false),
            videoTutorialUrl = j.optString("videoTutorialUrl", AppLinks.DEFAULT_VIDEO_TUTORIAL_URL)
                .ifBlank { AppLinks.DEFAULT_VIDEO_TUTORIAL_URL }
        )
    }

    private fun defaultProfiles(): List<ControllerProfile> = listOf(
        ControllerProfile(
            id = "default-balanced",
            name = "Balanced (Default)",
            leftStick = StickSensitivityConfig.fromPreset(SensitivityPreset.BALANCED),
            rightStick = StickSensitivityConfig.fromPreset(SensitivityPreset.BALANCED)
        ),
        ControllerProfile(
            id = "preset-precise",
            name = "Precise / Shooter",
            leftStick = StickSensitivityConfig.fromPreset(SensitivityPreset.BALANCED),
            rightStick = StickSensitivityConfig.fromPreset(SensitivityPreset.PRECISE)
        ),
        ControllerProfile(
            id = "preset-racing",
            name = "Racing / Forza Horizon",
            leftStick = StickSensitivityConfig(deadZone = 0.04f, sensitivityX = 1.15f, curveType = ResponseCurveType.CUSTOM, customExponent = 1.25f),
            rightStick = StickSensitivityConfig.fromPreset(SensitivityPreset.BALANCED)
        )
    )

    private fun serializeProfile(p: ControllerProfile): JSONObject = JSONObject().apply {
        put("id", p.id)
        put("name", p.name)
        put("themeName", p.themeName)
        put("customAccentHex", p.customAccentHex)
        put("leftStick", serializeStick(p.leftStick))
        put("rightStick", serializeStick(p.rightStick))
        put("haptics", JSONObject().apply {
            put("masterEnabled", p.haptics.masterEnabled)
            put("intensity", p.haptics.intensity.toDouble())
            put("buttonFeedback", p.haptics.buttonFeedback)
            put("dpadFeedback", p.haptics.dpadFeedback)
            put("uiFeedback", p.haptics.uiFeedback)
            put("analogClickFeedback", p.haptics.analogClickFeedback)
            put("customDurationMs", p.haptics.customDurationMs)
            put("pcRumbleEnabled", p.haptics.pcRumbleEnabled)
        })
        put("layout", JSONObject().apply {
            put("id", p.layout.id)
            put("name", p.layout.name)
            put("buttonColorHex", p.layout.buttonColorHex)
            put("buttonOpacity", p.layout.buttonOpacity.toDouble())
            put("buttonScale", p.layout.buttonScale.toDouble())
            put("buttonShape", p.layout.buttonShape.name)
            put("stickScale", p.layout.stickScale.toDouble())
            put("stickColorHex", p.layout.stickColorHex)
            put("backgroundHex", p.layout.backgroundHex)
            put("layoutOpacity", p.layout.layoutOpacity.toDouble())
            put("controls", JSONObject().apply {
                p.layout.controls.forEach { (k, v) ->
                    put(k, JSONObject().apply {
                        put("dx", v.dx.toDouble())
                        put("dy", v.dy.toDouble())
                        put("opacity", v.opacity.toDouble())
                        put("scale", v.scale.toDouble())
                        put("visible", v.visible)
                    })
                }
            })
        })
    }

    private fun serializeStick(s: StickSensitivityConfig): JSONObject = JSONObject().apply {
        put("sensitivityX", s.sensitivityX.toDouble())
        put("sensitivityY", s.sensitivityY.toDouble())
        put("deadZone", s.deadZone.toDouble())
        put("outerDeadZone", s.outerDeadZone.toDouble())
        put("curveType", s.curveType.name)
        put("customExponent", s.customExponent.toDouble())
        put("invertX", s.invertX)
        put("invertY", s.invertY)
        put("smoothing", s.smoothing.toDouble())
        put("mode", s.mode.name)
        put("centerOffsetX", s.centerOffsetX.toDouble())
        put("centerOffsetY", s.centerOffsetY.toDouble())
    }

    private fun parseProfile(j: JSONObject): ControllerProfile {
        val h = j.optJSONObject("haptics") ?: JSONObject()
        val l = j.optJSONObject("layout") ?: JSONObject()
        val controlsJson = l.optJSONObject("controls") ?: l.optJSONObject("offsets")
        val controls = mutableMapOf<String, ControlCustomization>()
        if (controlsJson != null) {
            controlsJson.keys().forEach { k ->
                val item = controlsJson.getJSONObject(k)
                controls[k] = ControlCustomization(
                    dx = item.optDouble("dx", 0.0).toFloat(),
                    dy = item.optDouble("dy", 0.0).toFloat(),
                    opacity = item.optDouble("opacity", 1.0).toFloat().coerceIn(0f, 1f),
                    scale = item.optDouble("scale", 1.0).toFloat().coerceIn(0.5f, 1.6f),
                    visible = item.optBoolean("visible", true)
                )
            }
        }
        // Repair previously corrupted #000000 custom accent from earlier bug
        val rawAccent = j.optString("customAccentHex", "")
        val cleanAccent = if (rawAccent.equals("#000000", ignoreCase = true)) "" else rawAccent

        return ControllerProfile(
            id = j.optString("id", UUID.randomUUID().toString()),
            name = j.optString("name", "Custom Profile"),
            themeName = j.optString("themeName", "Midnight"),
            customAccentHex = cleanAccent,
            leftStick = parseStick(j.optJSONObject("leftStick")),
            rightStick = parseStick(j.optJSONObject("rightStick")),
            haptics = HapticsSettings(
                masterEnabled = h.optBoolean("masterEnabled", true),
                intensity = h.optDouble("intensity", 0.85).toFloat(),
                buttonFeedback = h.optBoolean("buttonFeedback", true),
                dpadFeedback = h.optBoolean("dpadFeedback", true),
                uiFeedback = h.optBoolean("uiFeedback", false),
                analogClickFeedback = h.optBoolean("analogClickFeedback", true),
                customDurationMs = h.optInt("customDurationMs", 18),
                pcRumbleEnabled = h.optBoolean("pcRumbleEnabled", true)
            ),
            layout = LayoutCustomization(
                id = l.optString("id", "default-xbox"),
                name = l.optString("name", "Standard Xbox"),
                buttonColorHex = l.optString("buttonColorHex", "#12171F"),
                buttonOpacity = l.optDouble("buttonOpacity", 0.92).toFloat().coerceIn(0f, 1f),
                buttonScale = l.optDouble("buttonScale", 1.0).toFloat(),
                buttonShape = runCatching { ButtonShapeOption.valueOf(l.optString("buttonShape", "CIRCLE")) }.getOrDefault(ButtonShapeOption.CIRCLE),
                stickScale = l.optDouble("stickScale", 1.0).toFloat(),
                stickColorHex = l.optString("stickColorHex", "#4ADE80"),
                backgroundHex = l.optString("backgroundHex", "#090C10"),
                layoutOpacity = l.optDouble("layoutOpacity", 1.0).toFloat().coerceIn(0f, 1f),
                controls = controls
            )
        )
    }

    private fun parseStick(j: JSONObject?): StickSensitivityConfig {
        if (j == null) return StickSensitivityConfig()
        return StickSensitivityConfig(
            sensitivityX = j.optDouble("sensitivityX", 1.0).toFloat(),
            sensitivityY = j.optDouble("sensitivityY", 1.0).toFloat(),
            deadZone = j.optDouble("deadZone", 0.08).toFloat(),
            outerDeadZone = j.optDouble("outerDeadZone", 0.05).toFloat(),
            curveType = runCatching { ResponseCurveType.valueOf(j.optString("curveType", "LINEAR")) }.getOrDefault(ResponseCurveType.LINEAR),
            customExponent = j.optDouble("customExponent", 1.5).toFloat(),
            invertX = j.optBoolean("invertX", false),
            invertY = j.optBoolean("invertY", false),
            smoothing = j.optDouble("smoothing", 0.0).toFloat(),
            mode = runCatching { JoystickMode.valueOf(j.optString("mode", "FIXED")) }.getOrDefault(JoystickMode.FIXED),
            centerOffsetX = j.optDouble("centerOffsetX", 0.0).toFloat(),
            centerOffsetY = j.optDouble("centerOffsetY", 0.0).toFloat()
        )
    }
}

package com.nexuscontroller.app.ui.screens

import android.Manifest
import android.app.Activity
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.view.WindowManager
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.rememberCoroutineScope
import androidx.core.content.ContextCompat
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CheckboxDefaults
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import com.nexuscontroller.app.BuildConfig
import com.nexuscontroller.app.data.AppLinks
import com.nexuscontroller.app.data.ButtonShapeOption
import com.nexuscontroller.app.data.ControlCustomization
import com.nexuscontroller.app.data.GamepadHudMode
import com.nexuscontroller.app.data.LayoutCustomization
import com.nexuscontroller.app.input.HapticFeedbackKind
import com.nexuscontroller.app.input.JoystickMode
import com.nexuscontroller.app.input.ResponseCurveType
import com.nexuscontroller.app.input.SensitivityPreset
import com.nexuscontroller.app.input.StickSensitivityConfig
import com.nexuscontroller.app.network.ConnectionPhase
import com.nexuscontroller.app.network.NexusClientManager
import com.nexuscontroller.app.network.QrImageDecoder
import com.nexuscontroller.app.network.QrParseResult
import com.nexuscontroller.app.network.QrPairingParser
import com.nexuscontroller.app.protocol.NexusProtocolV1
import com.nexuscontroller.app.ui.components.AnimatedConnectionDiagram
import com.nexuscontroller.app.ui.components.GamepadControlIds
import com.nexuscontroller.app.ui.components.QrCameraScannerDialog
import com.nexuscontroller.app.ui.components.SensitivityCurvePreviewCanvas
import com.nexuscontroller.app.ui.components.XboxGamepadLayout
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import com.nexuscontroller.app.ui.theme.LocalControllerPalette
import com.nexuscontroller.app.ui.theme.StatusColors
import com.nexuscontroller.app.ui.theme.ThemeRegistry
import java.util.Calendar
import kotlin.math.roundToInt

enum class AppRoute {
    ONBOARDING,
    HOME,
    CONNECT,
    HOW_TO_CONNECT,
    CONTROLLER,
    LAYOUT_EDITOR,
    PROFILES,
    SENSITIVITY,
    HAPTICS,
    APPEARANCE,
    SETTINGS,
    DIAGNOSTICS,
    ABOUT
}

@Composable
private fun appTextFieldColors() = LocalControllerPalette.current.let { p ->
    OutlinedTextFieldDefaults.colors(
        focusedTextColor = p.textPrimary,
        unfocusedTextColor = p.textPrimary,
        focusedBorderColor = p.accentBright,
        unfocusedBorderColor = p.borderSubtle,
        focusedLabelColor = p.accentBright,
        unfocusedLabelColor = p.textSecondary,
        cursorColor = p.accentBright
    )
}

@Composable
private fun ScreenHeader(title: String, onBack: (() -> Unit)? = null) {
    val palette = LocalControllerPalette.current
    Row(
        modifier = Modifier.fillMaxWidth(),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically
    ) {
        Text(
            text = title,
            fontSize = 21.sp,
            fontWeight = FontWeight.Bold,
            color = palette.textPrimary,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
            modifier = Modifier.weight(1f)
        )
        if (onBack != null) {
            Spacer(Modifier.width(8.dp))
            OutlinedButton(
                onClick = onBack,
                modifier = Modifier.heightIn(min = 40.dp)
            ) {
                Text("Back", color = palette.textPrimary, maxLines = 1, softWrap = false)
            }
        }
    }
}

@Composable
fun OnboardingGuideScreen(
    client: NexusClientManager,
    onFinish: () -> Unit
) {
    val palette = LocalControllerPalette.current
    var step by remember { mutableStateOf(0) }

    val titles = listOf(
        "Welcome to Controller",
        "Connect in 3 Simple Steps",
        "Customize & Play"
    )
    val bodies = listOf(
        "Turn your Android phone into a low-latency wireless Xbox 360 game controller for Windows.\n\n• Zero ads, zero subscriptions, 100% free\n• Real Xbox 360 virtual controller output\n• Supports PC-to-Android game rumble",
        "1. Install & run Controller on your Windows PC or laptop (download ControllerSetup.exe from GitHub Releases).\n2. Connect phone & PC to the same Wi-Fi.\n3. Tap Connect to PC -> Scan LAN (or enter IP), type the 6-digit PIN shown on PC, and tap Pair.",
        "• Use How to Connect anytime for an animated visual guide & video tutorial.\n• Use Settings to pick Minimal Pill, Compact Bar, or Full-Screen Hidden HUD.\n• Customize button opacity (0–100%) and sensitivity curves."
    )

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
            .padding(24.dp),
        verticalArrangement = Arrangement.SpaceBetween
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text("Quick Start Guide (${step + 1}/3)", fontSize = 13.sp, color = palette.accentBright, fontWeight = FontWeight.SemiBold)
            OutlinedButton(onClick = {
                client.updateAppSettings { it.copy(hasCompletedOnboarding = true) }
                onFinish()
            }) {
                Text("Skip", color = palette.textSecondary, maxLines = 1)
            }
        }

        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(16.dp))
                .background(palette.bgCard)
                .border(1.dp, palette.borderSubtle, RoundedCornerShape(16.dp))
                .padding(22.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Text(titles[step], fontSize = 22.sp, fontWeight = FontWeight.Bold, color = palette.textPrimary)
            Text(bodies[step], fontSize = 14.5.sp, lineHeight = 22.sp, color = palette.textSecondary)
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            if (step > 0) {
                OutlinedButton(
                    onClick = { step-- },
                    modifier = Modifier.weight(1f).heightIn(min = 50.dp),
                    shape = RoundedCornerShape(12.dp)
                ) {
                    Text("Previous", color = palette.textPrimary, maxLines = 1)
                }
            }
            Button(
                onClick = {
                    if (step < 2) {
                        step++
                    } else {
                        client.updateAppSettings { it.copy(hasCompletedOnboarding = true) }
                        onFinish()
                    }
                },
                colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
                modifier = Modifier.weight(1f).heightIn(min = 50.dp),
                shape = RoundedCornerShape(12.dp)
            ) {
                Text(
                    if (step < 2) "Next" else "Get Started",
                    color = palette.onAccent,
                    fontWeight = FontWeight.Bold,
                    maxLines = 1
                )
            }
        }
    }
}

@Composable
fun HomeScreen(
    client: NexusClientManager,
    onNavigate: (AppRoute) -> Unit
) {
    val palette = LocalControllerPalette.current
    val session by client.session.collectAsState()
    val persisted by client.persistedState.collectAsState()
    val activeProf = persisted.profiles.firstOrNull { it.id == persisted.activeProfileId } ?: persisted.profiles.first()

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
            .verticalScroll(rememberScrollState())
            .padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        Text("Controller", fontSize = 26.sp, fontWeight = FontWeight.Bold, color = palette.textPrimary)
        Text("PRECISION GAMING INPUT", fontSize = 11.sp, fontWeight = FontWeight.SemiBold, color = palette.textMuted)

        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(14.dp))
                .background(palette.bgCard)
                .border(1.dp, palette.borderSubtle, RoundedCornerShape(14.dp))
                .padding(16.dp)
        ) {
            Text("CONNECTION STATUS", fontSize = 11.sp, color = palette.textMuted, fontWeight = FontWeight.SemiBold)
            Spacer(Modifier.height(6.dp))
            Text(
                text = if (session.phase == ConnectionPhase.CONNECTED) "Connected to ${session.hostName}" else "Not Connected",
                fontSize = 18.sp,
                fontWeight = FontWeight.Bold,
                color = if (session.phase == ConnectionPhase.CONNECTED) palette.accentBright else palette.textPrimary
            )
            Spacer(Modifier.height(4.dp))
            Text(session.statusMessage, fontSize = 13.sp, color = palette.textSecondary)
            Spacer(Modifier.height(6.dp))
            Text(
                text = "Active Profile: ${activeProf.name}",
                fontSize = 12.sp,
                color = palette.accentBright,
                fontWeight = FontWeight.Medium
            )
            if (session.phase == ConnectionPhase.CONNECTED) {
                Spacer(Modifier.height(4.dp))
                Text(
                    "Slot ${session.assignedSlot + 1} · RTT: ${"%.1f".format(session.rttMs)} ms · ${session.transmitHz} Hz",
                    fontSize = 12.sp,
                    fontFamily = FontFamily.Monospace,
                    color = palette.textSecondary
                )
            }
        }

        Button(
            onClick = {
                client.hapticsEngine.triggerControlFeedback(HapticFeedbackKind.UI)
                onNavigate(AppRoute.CONTROLLER)
            },
            colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
            modifier = Modifier.fillMaxWidth().heightIn(min = 52.dp),
            shape = RoundedCornerShape(12.dp)
        ) {
            Text("Open Controller", fontSize = 16.sp, fontWeight = FontWeight.Bold, color = palette.onAccent, maxLines = 1, softWrap = false)
        }

        val tiles = listOf(
            "Connect to PC" to AppRoute.CONNECT,
            "How to Connect" to AppRoute.HOW_TO_CONNECT,
            "Profiles" to AppRoute.PROFILES,
            "Sensitivity" to AppRoute.SENSITIVITY,
            "Layout Editor" to AppRoute.LAYOUT_EDITOR,
            "Haptics" to AppRoute.HAPTICS,
            "Appearance" to AppRoute.APPEARANCE,
            "Settings" to AppRoute.SETTINGS,
            "Diagnostics" to AppRoute.DIAGNOSTICS,
            "About" to AppRoute.ABOUT
        )

        tiles.chunked(2).forEach { pair ->
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                pair.forEach { (label, route) ->
                    OutlinedButton(
                        onClick = {
                            client.hapticsEngine.triggerControlFeedback(HapticFeedbackKind.UI)
                            onNavigate(route)
                        },
                        modifier = Modifier.weight(1f).heightIn(min = 46.dp),
                        shape = RoundedCornerShape(12.dp)
                    ) {
                        Text(label, color = palette.textPrimary, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis, fontSize = 13.5.sp)
                    }
                }
            }
        }

        Spacer(Modifier.height(2.dp))
        Text("Powered by CodeSpecter", fontSize = 11.5.sp, color = palette.textMuted, modifier = Modifier.align(Alignment.CenterHorizontally))
    }
}

@Composable
fun ConnectScreen(
    client: NexusClientManager,
    onBack: () -> Unit,
    onOpenGuide: () -> Unit,
    onOpenController: () -> Unit
) {
    val palette = LocalControllerPalette.current
    val context = LocalContext.current
    val coroutineScope = rememberCoroutineScope()
    val session by client.session.collectAsState()
    val hosts by client.discoveredHosts.collectAsState()
    val persisted by client.persistedState.collectAsState()

    var manualIp by remember { mutableStateOf(persisted.lastHostIp.ifBlank { "192.168.1." }) }
    var pinCode by remember { mutableStateOf("") }
    var showQrScanner by remember { mutableStateOf(false) }
    var qrFeedback by remember { mutableStateOf<Pair<Boolean, String>?>(null) } // isError to msg

    fun handleDecodedQrString(raw: String) {
        when (val res = QrPairingParser.parse(raw)) {
            is QrParseResult.Invalid -> {
                qrFeedback = true to res.message
            }
            is QrParseResult.Valid -> {
                manualIp = res.payload.preferredIp
                qrFeedback = false to "QR recognized (${res.payload.machineName} · ${res.payload.preferredIp}). Connecting..."
                client.connectWithQrPayload(res.payload)
            }
        }
    }

    val photoPickerLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.PickVisualMedia()
    ) { uri ->
        if (uri != null) {
            qrFeedback = false to "Reading QR image..."
            coroutineScope.launch {
                val decoded = withContext(Dispatchers.IO) {
                    QrImageDecoder.decodeFromUri(context, uri)
                }
                decoded.onSuccess { text ->
                    handleDecodedQrString(text)
                }.onFailure { err ->
                    qrFeedback = true to (err.message ?: "Could not decode QR code from selected image.")
                }
            }
        }
    }

    val cameraPermissionLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission()
    ) { granted ->
        if (granted) {
            qrFeedback = null
            showQrScanner = true
        } else {
            qrFeedback = true to "Camera permission denied. You can upload a QR image from gallery or use Manual IP & PIN."
        }
    }

    Box(modifier = Modifier.fillMaxSize().background(palette.bgPrimary)) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .padding(20.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            ScreenHeader("Connect to Windows PC", onBack = onBack)

            Text(
                text = session.statusMessage,
                fontSize = 13.sp,
                color = if (session.phase == ConnectionPhase.ERROR) StatusColors.Red else palette.accentBright
            )

            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Button(
                    onClick = { client.discoverLanHosts() },
                    colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
                    modifier = Modifier.weight(1f).heightIn(min = 48.dp),
                    shape = RoundedCornerShape(10.dp)
                ) {
                    Text("Scan LAN", color = palette.onAccent, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                }

                if (session.phase == ConnectionPhase.CONNECTED) {
                    OutlinedButton(
                        onClick = { client.disconnect() },
                        modifier = Modifier.weight(1f).heightIn(min = 48.dp),
                        shape = RoundedCornerShape(10.dp)
                    ) {
                        Text("Disconnect", color = StatusColors.Red, maxLines = 1, softWrap = false)
                    }
                }
            }

            // Optional Instant QR Pairing Options
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                OutlinedButton(
                    onClick = {
                        val granted = ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED
                        if (granted) {
                            qrFeedback = null
                            showQrScanner = true
                        } else {
                            cameraPermissionLauncher.launch(Manifest.permission.CAMERA)
                        }
                    },
                    modifier = Modifier.weight(1f).heightIn(min = 46.dp),
                    shape = RoundedCornerShape(10.dp)
                ) {
                    Text("Scan QR (Camera)", color = palette.accentBright, fontWeight = FontWeight.SemiBold, fontSize = 12.5.sp, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                }

                OutlinedButton(
                    onClick = {
                        photoPickerLauncher.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly))
                    },
                    modifier = Modifier.weight(1f).heightIn(min = 46.dp),
                    shape = RoundedCornerShape(10.dp)
                ) {
                    Text("Upload QR Image", color = palette.textPrimary, fontWeight = FontWeight.SemiBold, fontSize = 12.5.sp, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                }
            }

            qrFeedback?.let { (isErr, msg) ->
                Text(
                    text = msg,
                    fontSize = 12.sp,
                    color = if (isErr) StatusColors.Red else palette.accentBright
                )
            }

            if (session.phase == ConnectionPhase.CONNECTED) {
                Button(
                    onClick = onOpenController,
                    colors = ButtonDefaults.buttonColors(containerColor = palette.accentBright),
                    modifier = Modifier.fillMaxWidth().heightIn(min = 50.dp),
                    shape = RoundedCornerShape(10.dp)
                ) {
                    Text("Open Controller", color = palette.onAccent, fontWeight = FontWeight.Bold, fontSize = 15.sp, maxLines = 1, softWrap = false)
                }
            }

            OutlinedTextField(
                value = pinCode,
                onValueChange = { if (it.length <= 6) pinCode = it },
                label = { Text("6-Digit Pairing PIN (from Controller Desktop)") },
                singleLine = true,
                colors = appTextFieldColors(),
                modifier = Modifier.fillMaxWidth()
            )

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                OutlinedTextField(
                    value = manualIp,
                    onValueChange = { manualIp = it },
                    label = { Text("Manual PC IP") },
                    singleLine = true,
                    colors = appTextFieldColors(),
                    modifier = Modifier.weight(1f)
                )
                Button(
                    onClick = {
                        client.connectAndPair(
                            hostIp = manualIp.trim(),
                            tcpPort = NexusProtocolV1.DEFAULT_PAIRING_TCP_PORT,
                            pinCode = pinCode
                        )
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
                    modifier = Modifier.heightIn(min = 52.dp),
                    shape = RoundedCornerShape(10.dp)
                ) {
                    Text("Pair", color = palette.onAccent, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                }
            }

            Text("Discovered PCs on LAN", fontSize = 14.sp, fontWeight = FontWeight.SemiBold, color = palette.textSecondary)

            OutlinedButton(
                onClick = onOpenGuide,
                modifier = Modifier.fillMaxWidth().heightIn(min = 46.dp),
                shape = RoundedCornerShape(10.dp)
            ) {
                Text(
                    "Need Windows PC App or Help? Open Visual Guide",
                    color = palette.accentBright,
                    fontWeight = FontWeight.SemiBold,
                    fontSize = 12.5.sp,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }

            LazyColumn(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                items(hosts, key = { it.ipAddress }) { host ->
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(12.dp))
                            .background(palette.bgCard)
                            .border(1.dp, palette.borderSubtle, RoundedCornerShape(12.dp))
                            .clickable {
                                manualIp = host.ipAddress
                                client.connectAndPair(host.ipAddress, host.tcpPort, pinCode, host.machineName)
                            }
                            .padding(14.dp)
                    ) {
                        Text(host.machineName, fontSize = 16.sp, fontWeight = FontWeight.Bold, color = palette.textPrimary)
                        Text(
                            "${host.ipAddress} · Slots ${host.activeSlots}/${host.maxSlots} · ${if (host.requiresPin) "PIN Required" else "Trusted"}",
                            fontSize = 12.sp,
                            color = palette.textSecondary
                        )
                    }
                }
            }
        }

        if (showQrScanner) {
            QrCameraScannerDialog(
                onQrDetected = { raw ->
                    showQrScanner = false
                    handleDecodedQrString(raw)
                },
                onPickGalleryInstead = {
                    showQrScanner = false
                    photoPickerLauncher.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly))
                },
                onDismiss = { showQrScanner = false }
            )
        }
    }
}

@Composable
fun ControllerScreen(
    client: NexusClientManager,
    onExit: () -> Unit
) {
    val palette = LocalControllerPalette.current
    val context = LocalContext.current
    val session by client.session.collectAsState()
    val persisted by client.persistedState.collectAsState()
    val appSettings = persisted.appSettings
    val prof = persisted.profiles.firstOrNull { it.id == persisted.activeProfileId } ?: persisted.profiles.first()

    // Immersive full-screen & keep-screen-on handling
    DisposableEffect(appSettings.immersiveFullscreen, appSettings.keepScreenOn) {
        val activity = context as? Activity
        val window = activity?.window
        if (window != null) {
            if (appSettings.keepScreenOn) {
                window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            }
            if (appSettings.immersiveFullscreen) {
                val controller = WindowCompat.getInsetsController(window, window.decorView)
                controller.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
                controller.hide(WindowInsetsCompat.Type.systemBars())
            }
        }
        onDispose {
            if (window != null) {
                window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                val controller = WindowCompat.getInsetsController(window, window.decorView)
                controller.show(WindowInsetsCompat.Type.systemBars())
            }
        }
    }

    // Distraction-free gamepad surface with user-selectable minimal/compact/hidden HUD
    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
    ) {
        Column(modifier = Modifier.fillMaxSize()) {
            if (appSettings.hudMode == GamepadHudMode.COMPACT_BAR) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .background(palette.bgCard)
                        .padding(horizontal = 12.dp, vertical = 4.dp),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = if (session.phase == ConnectionPhase.CONNECTED) {
                            "Slot ${session.assignedSlot + 1} · ${"%.1f".format(session.rttMs)} ms"
                        } else {
                            "Offline Preview"
                        },
                        fontSize = 11.5.sp,
                        fontFamily = FontFamily.Monospace,
                        color = if (session.phase == ConnectionPhase.CONNECTED) palette.accentBright else StatusColors.Amber,
                        maxLines = 1,
                        modifier = Modifier.weight(1f)
                    )
                    OutlinedButton(onClick = onExit, modifier = Modifier.heightIn(min = 32.dp)) {
                        Text("Exit", fontSize = 11.sp, color = palette.textPrimary, maxLines = 1)
                    }
                }
            }

            XboxGamepadLayout(
                inputState = client.inputState,
                hapticsEngine = client.hapticsEngine,
                layout = prof.layout,
                leftStickMode = prof.leftStick.mode,
                rightStickMode = prof.rightStick.mode,
                modifier = Modifier.weight(1f)
            )
        }

        if (appSettings.hudMode == GamepadHudMode.MINIMAL_PILL) {
            Row(
                modifier = Modifier
                    .align(Alignment.TopCenter)
                    .padding(top = 56.dp)
                    .clip(RoundedCornerShape(20.dp))
                    .background(palette.bgCard.copy(alpha = 0.72f))
                    .border(1.dp, palette.borderSubtle.copy(alpha = 0.7f), RoundedCornerShape(20.dp))
                    .padding(horizontal = 10.dp, vertical = 4.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Text(
                    text = if (session.phase == ConnectionPhase.CONNECTED) "● ${"%.0f".format(session.rttMs)}ms" else "○ Offline",
                    fontSize = 10.5.sp,
                    fontFamily = FontFamily.Monospace,
                    color = if (session.phase == ConnectionPhase.CONNECTED) palette.accentBright else StatusColors.Amber
                )
                Text(
                    text = "✕",
                    fontSize = 12.sp,
                    fontWeight = FontWeight.Bold,
                    color = palette.textSecondary,
                    modifier = Modifier.clickable { onExit() }.padding(horizontal = 4.dp)
                )
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun LayoutEditorScreen(
    client: NexusClientManager,
    onBack: () -> Unit
) {
    val palette = LocalControllerPalette.current
    val persisted by client.persistedState.collectAsState()
    val prof = persisted.profiles.firstOrNull { it.id == persisted.activeProfileId } ?: persisted.profiles.first()
    val layout = prof.layout
    val clipboard = LocalClipboardManager.current

    var selectedControlId by remember { mutableStateOf(GamepadControlIds.WHOLE_PAD) }
    var moveEnabled by remember { mutableStateOf(false) }
    var statusNote by remember { mutableStateOf("Select a control below; check 'Move' to drag it") }

    val selectedLabel = GamepadControlIds.allSelectableControls.firstOrNull { it.first == selectedControlId }?.second ?: "Whole Pad"
    val selectedCfg = layout.controlFor(selectedControlId)

    fun updateSelectedControl(transform: (ControlCustomization) -> ControlCustomization) {
        if (selectedControlId == GamepadControlIds.WHOLE_PAD) return
        client.updateActiveProfile { p ->
            val cur = p.layout.controlFor(selectedControlId)
            val nextMap = p.layout.controls + (selectedControlId to transform(cur))
            p.copy(layout = p.layout.copy(controls = nextMap))
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
    ) {
        // Editor top toolbar
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .background(palette.bgCard)
                .padding(horizontal = 12.dp, vertical = 6.dp),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(statusNote, fontSize = 11.5.sp, color = palette.accentBright, modifier = Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis)
            Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                OutlinedButton(onClick = {
                    client.updateActiveProfile { it.copy(layout = LayoutCustomization()) }
                    statusNote = "All controls reset"
                }) { Text("Reset All", fontSize = 11.sp, color = palette.textPrimary, maxLines = 1) }

                OutlinedButton(onClick = {
                    clipboard.setText(AnnotatedString(client.exportActiveProfileJson()))
                    statusNote = "Profile/Layout JSON copied"
                }) { Text("Export", fontSize = 11.sp, color = palette.textPrimary, maxLines = 1) }

                Button(
                    onClick = onBack,
                    colors = ButtonDefaults.buttonColors(containerColor = palette.accent)
                ) { Text("Done", fontSize = 11.sp, color = palette.onAccent, fontWeight = FontWeight.Bold, maxLines = 1) }
            }
        }

        // Dedicated non-overlapping control selector strip
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .background(palette.bgElevated)
                .horizontalScroll(rememberScrollState())
                .padding(horizontal = 10.dp, vertical = 6.dp),
            horizontalArrangement = Arrangement.spacedBy(6.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            GamepadControlIds.allSelectableControls.forEach { (id, label) ->
                val active = selectedControlId == id
                Box(
                    modifier = Modifier
                        .clip(RoundedCornerShape(8.dp))
                        .background(if (active) palette.accent else palette.bgCard)
                        .border(1.dp, if (active) palette.accentBright else palette.borderSubtle, RoundedCornerShape(8.dp))
                        .clickable { selectedControlId = id }
                        .padding(horizontal = 10.dp, vertical = 6.dp)
                ) {
                    Text(
                        text = label,
                        fontSize = 11.sp,
                        fontWeight = if (active) FontWeight.Bold else FontWeight.Medium,
                        color = if (active) palette.onAccent else palette.textPrimary,
                        maxLines = 1
                    )
                }
            }
        }

        Row(modifier = Modifier.fillMaxSize()) {
            // Live interactive preview
            Box(modifier = Modifier.weight(1.4f)) {
                XboxGamepadLayout(
                    inputState = client.inputState,
                    layout = layout,
                    editMode = true,
                    selectedControlId = selectedControlId,
                    moveEnabled = moveEnabled,
                    onControlSelected = { id -> selectedControlId = id },
                    onControlDragged = { id, dx, dy ->
                        if (moveEnabled && id == selectedControlId && id != GamepadControlIds.WHOLE_PAD) {
                            client.updateActiveProfile { p ->
                                val cur = p.layout.controlFor(id)
                                val nextMap = p.layout.controls + (id to cur.copy(dx = cur.dx + dx, dy = cur.dy + dy))
                                p.copy(layout = p.layout.copy(controls = nextMap))
                            }
                        }
                    }
                )
            }

            // Customization Controls Side Panel
            Column(
                modifier = Modifier
                    .weight(0.85f)
                    .background(palette.bgCard)
                    .verticalScroll(rememberScrollState())
                    .padding(10.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Text("Editing: $selectedLabel", fontWeight = FontWeight.Bold, fontSize = 13.5.sp, color = palette.accentBright)

                // Whole-pad opacity 0-100% (always available)
                Text("Whole Pad Opacity: ${(layout.layoutOpacity * 100).roundToInt()}%", fontSize = 11.sp, color = palette.textPrimary)
                Slider(
                    value = layout.layoutOpacity,
                    onValueChange = { v -> client.updateActiveProfile { it.copy(layout = it.layout.copy(layoutOpacity = v.coerceIn(0f, 1f))) } },
                    valueRange = 0f..1f
                )

                if (selectedControlId != GamepadControlIds.WHOLE_PAD) {
                    // Explicit Move checkbox so controls never shift accidentally
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Checkbox(
                            checked = moveEnabled,
                            onCheckedChange = { moveEnabled = it },
                            colors = CheckboxDefaults.colors(checkedColor = palette.accent)
                        )
                        Text("Move '$selectedLabel'", fontSize = 12.sp, fontWeight = FontWeight.SemiBold, color = palette.textPrimary)
                    }

                    // Nudge arrows when Move is checked
                    if (moveEnabled) {
                        Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                            listOf("◀" to (-8f to 0f), "▲" to (0f to -8f), "▼" to (0f to 8f), "▶" to (8f to 0f)).forEach { (arrow, delta) ->
                                OutlinedButton(
                                    onClick = { updateSelectedControl { it.copy(dx = it.dx + delta.first, dy = it.dy + delta.second) } },
                                    modifier = Modifier.weight(1f).heightIn(min = 34.dp)
                                ) {
                                    Text(arrow, fontSize = 11.sp, color = palette.textPrimary)
                                }
                            }
                        }
                    }

                    Text("Button Opacity: ${(selectedCfg.opacity * 100).roundToInt()}%", fontSize = 11.sp, color = palette.textPrimary)
                    Slider(
                        value = selectedCfg.opacity,
                        onValueChange = { v -> updateSelectedControl { it.copy(opacity = v.coerceIn(0f, 1f)) } },
                        valueRange = 0f..1f
                    )

                    Text("Button Size: ${(selectedCfg.scale * 100).roundToInt()}%", fontSize = 11.sp, color = palette.textPrimary)
                    Slider(
                        value = selectedCfg.scale,
                        onValueChange = { v -> updateSelectedControl { it.copy(scale = v.coerceIn(0.5f, 1.6f)) } },
                        valueRange = 0.5f..1.6f
                    )

                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                        Text("Visible", fontSize = 12.sp, color = palette.textPrimary)
                        Switch(checked = selectedCfg.visible, onCheckedChange = { vis -> updateSelectedControl { it.copy(visible = vis) } })
                    }

                    OutlinedButton(
                        onClick = { updateSelectedControl { ControlCustomization() }; statusNote = "Reset $selectedLabel" },
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Text("Reset $selectedLabel", fontSize = 11.sp, color = palette.textPrimary)
                    }
                } else {
                    Text("All Buttons Opacity: ${(layout.buttonOpacity * 100).roundToInt()}%", fontSize = 11.sp, color = palette.textPrimary)
                    Slider(
                        value = layout.buttonOpacity,
                        onValueChange = { v -> client.updateActiveProfile { it.copy(layout = it.layout.copy(buttonOpacity = v.coerceIn(0f, 1f))) } },
                        valueRange = 0f..1f
                    )

                    Text("Global Button Size: ${(layout.buttonScale * 100).roundToInt()}%", fontSize = 11.sp, color = palette.textPrimary)
                    Slider(
                        value = layout.buttonScale,
                        onValueChange = { v -> client.updateActiveProfile { it.copy(layout = it.layout.copy(buttonScale = v)) } },
                        valueRange = 0.65f..1.45f
                    )

                    Text("Stick Size: ${(layout.stickScale * 100).roundToInt()}%", fontSize = 11.sp, color = palette.textPrimary)
                    Slider(
                        value = layout.stickScale,
                        onValueChange = { v -> client.updateActiveProfile { it.copy(layout = it.layout.copy(stickScale = v)) } },
                        valueRange = 0.65f..1.45f
                    )

                    Text("Button Shape", fontSize = 11.sp, color = palette.textSecondary)
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        ButtonShapeOption.entries.forEach { shape ->
                            OutlinedButton(onClick = { client.updateActiveProfile { it.copy(layout = it.layout.copy(buttonShape = shape)) } }) {
                                Text(shape.name, fontSize = 10.sp, color = if (layout.buttonShape == shape) palette.accentBright else palette.textPrimary)
                            }
                        }
                    }

                    Text("Button Color", fontSize = 11.sp, color = palette.textSecondary)
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        listOf("#12171F", "#1E293B", "#142B22", "#2B1820", "#1E1B4B").forEach { hex ->
                            Box(
                                modifier = Modifier
                                    .size(28.dp)
                                    .clip(RoundedCornerShape(6.dp))
                                    .background(ThemeRegistry.parseColorSafe(hex, palette.bgCard))
                                    .border(1.5.dp, if (layout.buttonColorHex == hex) palette.accentBright else palette.borderSubtle, RoundedCornerShape(6.dp))
                                    .clickable { client.updateActiveProfile { it.copy(layout = it.layout.copy(buttonColorHex = hex)) } }
                            )
                        }
                    }

                    Text("Stick Accent Color", fontSize = 11.sp, color = palette.textSecondary)
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        listOf("#4ADE80", "#38BDF8", "#A78BFA", "#F87171", "#FACC15").forEach { hex ->
                            Box(
                                modifier = Modifier
                                    .size(28.dp)
                                    .clip(RoundedCornerShape(6.dp))
                                    .background(ThemeRegistry.parseColorSafe(hex, palette.accentBright))
                                    .border(1.5.dp, if (layout.stickColorHex == hex) Color.White else palette.borderSubtle, RoundedCornerShape(6.dp))
                                    .clickable { client.updateActiveProfile { it.copy(layout = it.layout.copy(stickColorHex = hex)) } }
                            )
                        }
                    }
                }
            }
        }
    }
}

@Composable
fun ProfilesScreen(
    client: NexusClientManager,
    onBack: () -> Unit
) {
    val palette = LocalControllerPalette.current
    val persisted by client.persistedState.collectAsState()
    var newName by remember { mutableStateOf("") }
    var importJson by remember { mutableStateOf("") }
    var feedback by remember { mutableStateOf("") }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
            .padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        ScreenHeader("Controller Profiles", onBack = onBack)

        if (feedback.isNotBlank()) {
            Text(feedback, fontSize = 12.sp, color = palette.accentBright)
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            OutlinedTextField(
                value = newName,
                onValueChange = { newName = it },
                label = { Text("New profile name") },
                singleLine = true,
                colors = appTextFieldColors(),
                modifier = Modifier.weight(1f)
            )
            Button(
                onClick = {
                    client.createProfile(newName.trim())
                    newName = ""
                },
                colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
                modifier = Modifier.heightIn(min = 50.dp)
            ) {
                Text("Create", color = palette.onAccent, fontWeight = FontWeight.Bold, maxLines = 1)
            }
        }

        LazyColumn(modifier = Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            items(persisted.profiles, key = { it.id }) { prof ->
                val isActive = prof.id == persisted.activeProfileId
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(12.dp))
                        .background(palette.bgCard)
                        .border(1.dp, if (isActive) palette.accentBright else palette.borderSubtle, RoundedCornerShape(12.dp))
                        .padding(14.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Text(
                        text = if (isActive) "${prof.name} (Active)" else prof.name,
                        fontSize = 15.sp,
                        fontWeight = FontWeight.Bold,
                        color = if (isActive) palette.accentBright else palette.textPrimary
                    )
                    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        Button(
                            onClick = { client.selectProfile(prof.id) },
                            colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
                            modifier = Modifier.weight(1f).heightIn(min = 40.dp)
                        ) {
                            Text("Use", color = palette.onAccent, fontWeight = FontWeight.Bold, maxLines = 1)
                        }
                        OutlinedButton(
                            onClick = { client.duplicateProfile(prof.id) },
                            modifier = Modifier.weight(1f).heightIn(min = 40.dp)
                        ) {
                            Text("Copy", color = palette.textPrimary, maxLines = 1)
                        }
                        OutlinedButton(
                            onClick = { client.deleteProfile(prof.id) },
                            modifier = Modifier.weight(1f).heightIn(min = 40.dp)
                        ) {
                            Text("Delete", color = StatusColors.Red, maxLines = 1)
                        }
                    }
                }
            }
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            OutlinedTextField(
                value = importJson,
                onValueChange = { importJson = it },
                label = { Text("Paste exported Profile JSON") },
                singleLine = true,
                colors = appTextFieldColors(),
                modifier = Modifier.weight(1f)
            )
            OutlinedButton(
                onClick = {
                    val res = client.importProfileJson(importJson)
                    feedback = res.fold(
                        onSuccess = { importJson = ""; "Imported '${it.name}'" },
                        onFailure = { "Invalid JSON: ${it.message}" }
                    )
                },
                modifier = Modifier.heightIn(min = 50.dp)
            ) {
                Text("Import", color = palette.textPrimary, maxLines = 1)
            }
        }
    }
}

@Composable
fun SensitivityScreen(
    client: NexusClientManager,
    onBack: () -> Unit
) {
    val palette = LocalControllerPalette.current
    val persisted by client.persistedState.collectAsState()
    val prof = persisted.profiles.firstOrNull { it.id == persisted.activeProfileId } ?: persisted.profiles.first()
    var editRight by remember { mutableStateOf(false) }
    val stick = if (editRight) prof.rightStick else prof.leftStick

    fun updateStick(transform: (StickSensitivityConfig) -> StickSensitivityConfig) {
        client.updateActiveProfile { p ->
            if (editRight) p.copy(rightStick = transform(p.rightStick))
            else p.copy(leftStick = transform(p.leftStick))
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
            .verticalScroll(rememberScrollState())
            .padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        ScreenHeader("Sensitivity & Response", onBack = onBack)

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Button(
                onClick = { editRight = false },
                colors = ButtonDefaults.buttonColors(containerColor = if (!editRight) palette.accent else palette.bgCard),
                modifier = Modifier.weight(1f).heightIn(min = 44.dp)
            ) {
                Text("Left Stick", color = if (!editRight) palette.onAccent else palette.textPrimary, fontWeight = FontWeight.Bold, maxLines = 1)
            }
            Button(
                onClick = { editRight = true },
                colors = ButtonDefaults.buttonColors(containerColor = if (editRight) palette.accent else palette.bgCard),
                modifier = Modifier.weight(1f).heightIn(min = 44.dp)
            ) {
                Text("Right Stick", color = if (editRight) palette.onAccent else palette.textPrimary, fontWeight = FontWeight.Bold, maxLines = 1)
            }
        }

        SensitivityCurvePreviewCanvas(config = stick)

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            listOf(
                "Balanced" to SensitivityPreset.BALANCED,
                "Precise" to SensitivityPreset.PRECISE,
                "Fast" to SensitivityPreset.FAST
            ).forEach { (label, preset) ->
                OutlinedButton(
                    onClick = { updateStick { StickSensitivityConfig.fromPreset(preset) } },
                    modifier = Modifier.weight(1f).heightIn(min = 40.dp)
                ) {
                    Text(label, fontSize = 12.sp, color = palette.textPrimary, maxLines = 1)
                }
            }
        }

        Text("Horizontal Sensitivity: ${(stick.sensitivityX * 100).roundToInt()}%", color = palette.textPrimary, fontSize = 13.sp)
        Slider(value = stick.sensitivityX, onValueChange = { v -> updateStick { it.copy(sensitivityX = v) } }, valueRange = 0f..2f)

        Text("Vertical Sensitivity: ${(stick.sensitivityY * 100).roundToInt()}%", color = palette.textPrimary, fontSize = 13.sp)
        Slider(value = stick.sensitivityY, onValueChange = { v -> updateStick { it.copy(sensitivityY = v) } }, valueRange = 0f..2f)

        Text("Inner Dead Zone: ${(stick.deadZone * 100).roundToInt()}%", color = palette.textPrimary, fontSize = 13.sp)
        Slider(value = stick.deadZone, onValueChange = { v -> updateStick { it.copy(deadZone = v) } }, valueRange = 0f..0.45f)

        Text("Outer Dead Zone: ${(stick.outerDeadZone * 100).roundToInt()}%", color = palette.textPrimary, fontSize = 13.sp)
        Slider(value = stick.outerDeadZone, onValueChange = { v -> updateStick { it.copy(outerDeadZone = v) } }, valueRange = 0f..0.35f)

        Text("Smoothing: ${(stick.smoothing * 100).roundToInt()}%", color = palette.textPrimary, fontSize = 13.sp)
        Slider(value = stick.smoothing, onValueChange = { v -> updateStick { it.copy(smoothing = v) } }, valueRange = 0f..0.90f)

        Text("Response Curve", color = palette.textSecondary, fontSize = 13.sp)
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            ResponseCurveType.entries.forEach { curve ->
                OutlinedButton(
                    onClick = { updateStick { it.copy(curveType = curve) } },
                    modifier = Modifier.weight(1f).heightIn(min = 40.dp)
                ) {
                    Text(
                        curve.name.lowercase().replaceFirstChar { it.uppercase() },
                        fontSize = 11.5.sp,
                        color = if (stick.curveType == curve) palette.accentBright else palette.textPrimary,
                        maxLines = 1
                    )
                }
            }
        }

        if (stick.curveType == ResponseCurveType.CUSTOM) {
            Text("Custom Exponent: ${"%.2f".format(stick.customExponent)}", color = palette.textPrimary, fontSize = 13.sp)
            Slider(value = stick.customExponent, onValueChange = { v -> updateStick { it.copy(customExponent = v) } }, valueRange = 0.4f..3.5f)
        }

        Row(verticalAlignment = Alignment.CenterVertically) {
            Checkbox(checked = stick.invertX, onCheckedChange = { v -> updateStick { it.copy(invertX = v) } })
            Text("Invert X", color = palette.textPrimary)
            Spacer(Modifier.width(16.dp))
            Checkbox(checked = stick.invertY, onCheckedChange = { v -> updateStick { it.copy(invertY = v) } })
            Text("Invert Y", color = palette.textPrimary)
        }

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedButton(
                onClick = {
                    val nextMode = if (stick.mode == JoystickMode.FIXED) JoystickMode.FLOATING else JoystickMode.FIXED
                    updateStick { it.copy(mode = nextMode) }
                },
                modifier = Modifier.weight(1f).heightIn(min = 44.dp)
            ) {
                Text("Mode: ${stick.mode.name}", color = palette.textPrimary, maxLines = 1, fontSize = 12.sp)
            }
            OutlinedButton(
                onClick = {
                    val snap = client.inputState.snapshot()
                    val cx = if (editRight) snap.rightStickX else snap.leftStickX
                    val cy = if (editRight) snap.rightStickY else snap.leftStickY
                    updateStick { it.copy(centerOffsetX = cx, centerOffsetY = cy) }
                },
                modifier = Modifier.weight(1f).heightIn(min = 44.dp)
            ) {
                Text("Calibrate Center", color = palette.accentBright, maxLines = 1, fontSize = 12.sp)
            }
        }
    }
}

@Composable
fun HapticsScreen(
    client: NexusClientManager,
    onBack: () -> Unit
) {
    val palette = LocalControllerPalette.current
    val persisted by client.persistedState.collectAsState()
    val prof = persisted.profiles.firstOrNull { it.id == persisted.activeProfileId } ?: persisted.profiles.first()
    val h = prof.haptics
    val caps = client.sensorCapabilities

    fun updateHaptics(transform: (com.nexuscontroller.app.input.HapticsSettings) -> com.nexuscontroller.app.input.HapticsSettings) {
        client.updateActiveProfile { it.copy(haptics = transform(it.haptics)) }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
            .verticalScroll(rememberScrollState())
            .padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        ScreenHeader("Haptics & Rumble", onBack = onBack)

        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(12.dp))
                .background(palette.bgCard)
                .border(1.dp, palette.borderSubtle, RoundedCornerShape(12.dp))
                .padding(14.dp)
        ) {
            Text(
                text = if (caps.hasVibrator) {
                    "Vibration Hardware Detected (${caps.vibratorActuators} actuator(s), Amplitude Control: ${caps.hasAmplitudeControl})"
                } else {
                    "No vibration hardware detected on this device"
                },
                fontSize = 13.sp,
                color = if (caps.hasVibrator) palette.accentBright else StatusColors.Amber
            )
        }

        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Text("Master Vibration", color = palette.textPrimary, fontSize = 15.sp, fontWeight = FontWeight.SemiBold)
            Switch(checked = h.masterEnabled, onCheckedChange = { v -> updateHaptics { it.copy(masterEnabled = v) } })
        }

        Text("Intensity: ${(h.intensity * 100).roundToInt()}%", color = palette.textPrimary, fontSize = 13.sp)
        Slider(value = h.intensity, onValueChange = { v -> updateHaptics { it.copy(intensity = v) } }, valueRange = 0.05f..1.0f)

        Text("Feedback Duration: ${h.customDurationMs} ms", color = palette.textPrimary, fontSize = 13.sp)
        Slider(
            value = h.customDurationMs.toFloat(),
            onValueChange = { v -> updateHaptics { it.copy(customDurationMs = v.roundToInt()) } },
            valueRange = 8f..80f
        )

        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Text("Button Press Feedback", color = palette.textPrimary)
            Switch(checked = h.buttonFeedback, onCheckedChange = { v -> updateHaptics { it.copy(buttonFeedback = v) } })
        }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Text("D-Pad Feedback", color = palette.textPrimary)
            Switch(checked = h.dpadFeedback, onCheckedChange = { v -> updateHaptics { it.copy(dpadFeedback = v) } })
        }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Text("Analog Click (L3/R3) Feedback", color = palette.textPrimary)
            Switch(checked = h.analogClickFeedback, onCheckedChange = { v -> updateHaptics { it.copy(analogClickFeedback = v) } })
        }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Text("UI Tap Feedback", color = palette.textPrimary)
            Switch(checked = h.uiFeedback, onCheckedChange = { v -> updateHaptics { it.copy(uiFeedback = v) } })
        }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Text("PC-to-Android Game Rumble", color = palette.textPrimary)
            Switch(checked = h.pcRumbleEnabled, onCheckedChange = { v -> updateHaptics { it.copy(pcRumbleEnabled = v) } })
        }

        Button(
            onClick = { client.hapticsEngine.testVibration() },
            enabled = caps.hasVibrator && h.masterEnabled,
            colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
            modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp)
        ) {
            Text("Test Vibration", color = palette.onAccent, fontWeight = FontWeight.Bold, maxLines = 1)
        }
    }
}

@Composable
fun AppearanceScreen(
    client: NexusClientManager,
    onBack: () -> Unit
) {
    val palette = LocalControllerPalette.current
    val persisted by client.persistedState.collectAsState()
    val prof = persisted.profiles.firstOrNull { it.id == persisted.activeProfileId } ?: persisted.profiles.first()
    var accentDraft by remember(prof.id, prof.themeName) {
        mutableStateOf(
            if (prof.customAccentHex.isNotBlank()) prof.customAccentHex
            else ThemeRegistry.colorToHex(palette.accent)
        )
    }
    var accentFeedback by remember { mutableStateOf("") }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
            .verticalScroll(rememberScrollState())
            .padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        ScreenHeader("Appearance & Themes", onBack = onBack)

        ThemeRegistry.presets.chunked(2).forEach { pair ->
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                pair.forEach { theme ->
                    val selected = prof.themeName.equals(theme.name, ignoreCase = true) && prof.customAccentHex.isBlank()
                    Row(
                        modifier = Modifier
                            .weight(1f)
                            .heightIn(min = 50.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .background(if (selected) palette.bgElevated else palette.bgCard)
                            .border(1.5.dp, if (selected) palette.accentBright else palette.borderSubtle, RoundedCornerShape(10.dp))
                            .clickable {
                                accentDraft = ThemeRegistry.colorToHex(theme.accent)
                                accentFeedback = ""
                                client.updateActiveProfile { it.copy(themeName = theme.name, customAccentHex = "") }
                            }
                            .padding(horizontal = 12.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .size(16.dp)
                                .clip(RoundedCornerShape(4.dp))
                                .background(theme.accent)
                        )
                        Text(
                            theme.name,
                            color = if (selected) palette.accentBright else palette.textPrimary,
                            fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium,
                            maxLines = 1
                        )
                    }
                }
                if (pair.size == 1) Spacer(Modifier.weight(1f))
            }
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            OutlinedTextField(
                value = accentDraft,
                onValueChange = { accentDraft = it },
                label = { Text("Custom Accent Hex (e.g. #10B981)") },
                singleLine = true,
                colors = appTextFieldColors(),
                modifier = Modifier.weight(1f)
            )
            Button(
                onClick = {
                    val parsed = ThemeRegistry.parseColorSafe(accentDraft, Color.Unspecified)
                    if (parsed != Color.Unspecified) {
                        val normalized = ThemeRegistry.colorToHex(parsed)
                        accentDraft = normalized
                        accentFeedback = "Applied $normalized"
                        client.updateActiveProfile { it.copy(customAccentHex = normalized) }
                    } else {
                        accentFeedback = "Invalid hex (use #RRGGBB)"
                    }
                },
                colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
                modifier = Modifier.heightIn(min = 52.dp)
            ) {
                Text("Apply", color = palette.onAccent, fontWeight = FontWeight.Bold, maxLines = 1)
            }
        }

        if (accentFeedback.isNotBlank()) {
            Text(accentFeedback, fontSize = 12.sp, color = palette.accentBright)
        }
    }
}

@Composable
fun SettingsScreen(
    client: NexusClientManager,
    onOpenGuide: () -> Unit,
    onBack: () -> Unit
) {
    val palette = LocalControllerPalette.current
    val persisted by client.persistedState.collectAsState()
    val s = persisted.appSettings

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
            .verticalScroll(rememberScrollState())
            .padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        ScreenHeader("Settings", onBack = onBack)

        Text("Transmission Rate (Polling Frequency)", fontSize = 14.sp, fontWeight = FontWeight.SemiBold, color = palette.textPrimary)
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            listOf(60, 90, 120).forEach { hz ->
                val selected = s.transmitHz == hz
                Button(
                    onClick = { client.updateAppSettings { it.copy(transmitHz = hz) } },
                    colors = ButtonDefaults.buttonColors(containerColor = if (selected) palette.accent else palette.bgCard),
                    modifier = Modifier.weight(1f).heightIn(min = 44.dp)
                ) {
                    Text("${hz} Hz", color = if (selected) palette.onAccent else palette.textPrimary, fontWeight = FontWeight.Bold, maxLines = 1)
                }
            }
        }

        Text("Gamepad Top Status HUD", fontSize = 14.sp, fontWeight = FontWeight.SemiBold, color = palette.textPrimary)
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            GamepadHudMode.entries.forEach { mode ->
                val selected = s.hudMode == mode
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(if (selected) palette.bgElevated else palette.bgCard)
                        .border(1.dp, if (selected) palette.accentBright else palette.borderSubtle, RoundedCornerShape(10.dp))
                        .clickable { client.updateAppSettings { it.copy(hudMode = mode) } }
                        .padding(14.dp),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = mode.label,
                        color = if (selected) palette.accentBright else palette.textPrimary,
                        fontWeight = FontWeight.Medium,
                        modifier = Modifier.weight(1f)
                    )
                    if (selected) {
                        Spacer(Modifier.width(10.dp))
                        Text(
                            text = "Selected",
                            color = palette.accentBright,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.SemiBold,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }
            }
        }

        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text("Immersive Full-Screen Gamepad", color = palette.textPrimary, fontWeight = FontWeight.Medium)
                Text("Hide phone status bar while playing", color = palette.textMuted, fontSize = 12.sp)
            }
            Switch(checked = s.immersiveFullscreen, onCheckedChange = { v -> client.updateAppSettings { it.copy(immersiveFullscreen = v) } })
        }

        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text("Keep Screen Awake", color = palette.textPrimary, fontWeight = FontWeight.Medium)
                Text("Prevent screen timeout while using controller", color = palette.textMuted, fontSize = 12.sp)
            }
            Switch(checked = s.keepScreenOn, onCheckedChange = { v -> client.updateAppSettings { it.copy(keepScreenOn = v) } })
        }

        OutlinedButton(
            onClick = onOpenGuide,
            modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp),
            shape = RoundedCornerShape(10.dp)
        ) {
            Text("View Quick Start Guide", color = palette.accentBright, fontWeight = FontWeight.SemiBold, maxLines = 1)
        }
    }
}

@Composable
fun DiagnosticsScreen(
    client: NexusClientManager,
    onBack: () -> Unit
) {
    val palette = LocalControllerPalette.current
    val session by client.session.collectAsState()
    val caps = client.sensorCapabilities

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
            .padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp)
    ) {
        ScreenHeader("Diagnostics", onBack = onBack)

        Text(
            "Phase: ${session.phase} | Sent: ${session.packetsSent} | RTT: ${"%.2f".format(session.rttMs)} ms | ${session.transmitHz} Hz",
            fontSize = 12.sp,
            fontFamily = FontFamily.Monospace,
            color = palette.accentBright
        )
        Text(
            "Hardware: Vibrator=${caps.hasVibrator} (${caps.vibratorActuators}) · Gyro=${caps.hasGyroscope} · Accel=${caps.hasAccelerometer}",
            fontSize = 12.sp,
            fontFamily = FontFamily.Monospace,
            color = palette.textSecondary
        )
        Text(
            "PC Rumble Motors: L=${session.lastLargeMotor} / R=${session.lastSmallMotor}",
            fontSize = 12.sp,
            fontFamily = FontFamily.Monospace,
            color = palette.textSecondary
        )

        LazyColumn(
            modifier = Modifier
                .fillMaxSize()
                .clip(RoundedCornerShape(12.dp))
                .background(palette.bgCard)
                .border(1.dp, palette.borderSubtle, RoundedCornerShape(12.dp))
                .padding(12.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            items(session.logs) { line ->
                Text(line, fontSize = 12.sp, fontFamily = FontFamily.Monospace, color = palette.textSecondary)
            }
        }
    }
}

@Composable
fun HowToConnectScreen(
    client: NexusClientManager,
    onGoToConnect: () -> Unit,
    onBack: () -> Unit
) {
    val palette = LocalControllerPalette.current
    val context = LocalContext.current
    val clipboard = LocalClipboardManager.current
    val persisted by client.persistedState.collectAsState()
    var videoUrlDraft by remember(persisted.appSettings.videoTutorialUrl) {
        mutableStateOf(persisted.appSettings.videoTutorialUrl)
    }
    var showVideoEditor by remember { mutableStateOf(false) }
    var statusMessage by remember { mutableStateOf("") }

    fun openUrl(url: String) {
        try {
            val intent = Intent(Intent.ACTION_VIEW, Uri.parse(url.trim())).apply {
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            context.startActivity(intent)
            statusMessage = ""
        } catch (ex: Exception) {
            statusMessage = "Unable to open browser: ${ex.message}"
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
            .verticalScroll(rememberScrollState())
            .padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        ScreenHeader("How to Connect", onBack = onBack)

        AnimatedConnectionDiagram()

        // Step-by-step visual cards
        val steps = listOf(
            "1. Install Controller on Your Windows PC" to "Download and run ControllerSetup.exe (or Controller.exe) on your Windows 10/11 laptop or desktop. Make sure ViGEmBus driver shows Ready.",
            "2. Join the Same Wi-Fi Network" to "Connect both your Android phone and Windows PC to the same Wi-Fi router. Turn off VPNs or mobile hotspot isolation.",
            "3. Scan LAN & Enter 6-Digit PIN" to "Tap Connect to PC -> Scan LAN (or enter the IP shown on the PC app), type the 6-digit PIN from Overview, and tap Pair.",
            "4. Troubleshooting Connection Timeouts" to "If the PC is not found or times out: allow UDP ports 42810, 42812 and TCP port 42811 in Windows Defender Firewall, or tap Manual PC IP."
        )

        steps.forEach { (title, body) ->
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(palette.bgCard)
                    .border(1.dp, palette.borderSubtle, RoundedCornerShape(12.dp))
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(4.dp)
            ) {
                Text(title, fontSize = 14.5.sp, fontWeight = FontWeight.Bold, color = palette.accentBright)
                Text(body, fontSize = 12.5.sp, lineHeight = 18.sp, color = palette.textSecondary)
            }
        }

        // Download Windows Desktop App Card
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(12.dp))
                .background(palette.bgCard)
                .border(1.dp, palette.accent.copy(alpha = 0.5f), RoundedCornerShape(12.dp))
                .padding(14.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Text("Install Controller on Your PC / Laptop", fontSize = 15.sp, fontWeight = FontWeight.Bold, color = palette.textPrimary)
            Text(
                "To connect your phone, open controller.codespecters.com/windows on your Windows PC or laptop and install the desktop app.",
                fontSize = 12.5.sp,
                color = palette.textSecondary
            )

            Button(
                onClick = { openUrl(AppLinks.WINDOWS_WEB_GUIDE_URL) },
                colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
                modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp),
                shape = RoundedCornerShape(10.dp)
            ) {
                Text("Open controller.codespecters.com/windows ↗", color = palette.onAccent, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }

            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                OutlinedButton(
                    onClick = { openUrl(AppLinks.WINDOWS_INSTALLER_DOWNLOAD_URL) },
                    modifier = Modifier.weight(1f).heightIn(min = 44.dp),
                    shape = RoundedCornerShape(10.dp)
                ) {
                    Text("Direct .EXE", color = palette.textPrimary, maxLines = 1, fontSize = 12.sp)
                }
                OutlinedButton(
                    onClick = {
                        clipboard.setText(AnnotatedString(AppLinks.WINDOWS_WEB_GUIDE_URL))
                        statusMessage = "Copied controller.codespecters.com/windows to clipboard"
                    },
                    modifier = Modifier.weight(1f).heightIn(min = 44.dp),
                    shape = RoundedCornerShape(10.dp)
                ) {
                    Text("Copy PC Link", color = palette.textPrimary, maxLines = 1, fontSize = 12.sp)
                }
            }
        }

        // Video Tutorial Section
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(12.dp))
                .background(palette.bgCard)
                .border(1.dp, palette.borderSubtle, RoundedCornerShape(12.dp))
                .padding(14.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Text("Video Setup Tutorial", fontSize = 15.sp, fontWeight = FontWeight.Bold, color = palette.textPrimary)
            Text("Watch a visual walkthrough or attach your own YouTube tutorial URL.", fontSize = 12.sp, color = palette.textSecondary)

            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Button(
                    onClick = { openUrl(videoUrlDraft) },
                    colors = ButtonDefaults.buttonColors(containerColor = palette.accentBright),
                    modifier = Modifier.weight(1f).heightIn(min = 46.dp),
                    shape = RoundedCornerShape(10.dp)
                ) {
                    Text("Watch Video Guide ↗", color = palette.onAccent, fontWeight = FontWeight.Bold, maxLines = 1)
                }
                OutlinedButton(
                    onClick = { showVideoEditor = !showVideoEditor },
                    modifier = Modifier.heightIn(min = 46.dp),
                    shape = RoundedCornerShape(10.dp)
                ) {
                    Text("Set URL", color = palette.textPrimary, maxLines = 1)
                }
            }

            if (showVideoEditor) {
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    OutlinedTextField(
                        value = videoUrlDraft,
                        onValueChange = { videoUrlDraft = it },
                        label = { Text("Video Tutorial URL") },
                        singleLine = true,
                        colors = appTextFieldColors(),
                        modifier = Modifier.weight(1f)
                    )
                    Button(
                        onClick = {
                            val clean = videoUrlDraft.trim().ifBlank { AppLinks.DEFAULT_VIDEO_TUTORIAL_URL }
                            videoUrlDraft = clean
                            client.updateAppSettings { it.copy(videoTutorialUrl = clean) }
                            statusMessage = "Video tutorial URL saved"
                            showVideoEditor = false
                        },
                        colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
                        modifier = Modifier.heightIn(min = 50.dp)
                    ) {
                        Text("Save", color = palette.onAccent, fontWeight = FontWeight.Bold)
                    }
                }
            }
        }

        if (statusMessage.isNotBlank()) {
            Text(statusMessage, fontSize = 12.sp, color = palette.accentBright)
        }

        Button(
            onClick = onGoToConnect,
            colors = ButtonDefaults.buttonColors(containerColor = palette.accent),
            modifier = Modifier.fillMaxWidth().heightIn(min = 50.dp),
            shape = RoundedCornerShape(12.dp)
        ) {
            Text("Go to Connect to PC", color = palette.onAccent, fontWeight = FontWeight.Bold, maxLines = 1)
        }
    }
}

@Composable
fun AboutScreen(onBack: () -> Unit) {
    val palette = LocalControllerPalette.current
    val context = LocalContext.current
    var launchError by remember { mutableStateOf<String?>(null) }
    val currentYear = remember { Calendar.getInstance().get(Calendar.YEAR) }

    fun openExternal(url: String) {
        try {
            val intent = Intent(Intent.ACTION_VIEW, Uri.parse(url)).apply {
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            context.startActivity(intent)
            launchError = null
        } catch (ex: Exception) {
            launchError = "Could not open browser for $url (${ex.message})"
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(palette.bgPrimary)
            .verticalScroll(rememberScrollState())
            .padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        ScreenHeader("About", onBack = onBack)

        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(16.dp))
                .background(palette.bgCard)
                .border(1.dp, palette.borderSubtle, RoundedCornerShape(16.dp))
                .padding(22.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Text("Controller", fontSize = 24.sp, fontWeight = FontWeight.Bold, color = palette.textPrimary)
            Text("PRECISION GAMING INPUT", fontSize = 10.5.sp, fontWeight = FontWeight.SemiBold, color = palette.textMuted)
            Spacer(Modifier.height(6.dp))
            Text("A CodeSpecter Project", fontSize = 16.sp, fontWeight = FontWeight.Bold, color = palette.textPrimary)
            Text("Developed by Ehteshamul Haque", fontSize = 13.5.sp, color = palette.textSecondary)

            Spacer(Modifier.height(10.dp))

            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(palette.bgElevated)
                    .border(1.dp, palette.borderSubtle, RoundedCornerShape(12.dp))
                    .clickable { openExternal("https://codespecters.com") }
                    .padding(14.dp),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(Modifier.weight(1f)) {
                    Text("Visit CodeSpecter", fontSize = 15.sp, fontWeight = FontWeight.Bold, color = palette.textPrimary)
                    Text("codespecters.com", fontSize = 12.sp, color = palette.textSecondary)
                }
                Spacer(Modifier.width(8.dp))
                Text("↗", fontSize = 16.sp, fontWeight = FontWeight.Bold, color = palette.accentBright, maxLines = 1, softWrap = false)
            }

            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(palette.bgElevated)
                    .border(1.dp, palette.borderSubtle, RoundedCornerShape(12.dp))
                    .clickable { openExternal("https://eh.codespecters.com") }
                    .padding(14.dp),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(Modifier.weight(1f)) {
                    Text("Developer Portfolio", fontSize = 15.sp, fontWeight = FontWeight.Bold, color = palette.textPrimary)
                    Text("eh.codespecters.com", fontSize = 12.sp, color = palette.textSecondary)
                }
                Spacer(Modifier.width(8.dp))
                Text("↗", fontSize = 16.sp, fontWeight = FontWeight.Bold, color = palette.accentBright, maxLines = 1, softWrap = false)
            }

            if (launchError != null) {
                Text(launchError!!, fontSize = 12.sp, color = StatusColors.Red)
            }

            Spacer(Modifier.height(6.dp))
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(10.dp))
                    .background(palette.bgPrimary)
                    .padding(12.dp),
                verticalArrangement = Arrangement.spacedBy(3.dp)
            ) {
                Text("Product: Controller", fontSize = 12.sp, color = palette.textSecondary)
                Text("Version: ${BuildConfig.VERSION_NAME}", fontSize = 12.sp, color = palette.textSecondary)
                Text("Developer: Ehteshamul Haque", fontSize = 12.sp, color = palette.textSecondary)
                Text("Brand: CodeSpecter", fontSize = 12.sp, color = palette.textSecondary)
                Text("Website: codespecters.com", fontSize = 12.sp, color = palette.textSecondary)
                Text("Portfolio: eh.codespecters.com", fontSize = 12.sp, color = palette.textSecondary)
            }

            Spacer(Modifier.height(4.dp))
            Text("© $currentYear CodeSpecter. All rights reserved.", fontSize = 11.5.sp, color = palette.textMuted)
        }
    }
}

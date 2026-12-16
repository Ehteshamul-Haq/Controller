package com.nexuscontroller.app.network

import android.content.Context
import android.hardware.Sensor
import android.hardware.SensorManager
import android.os.Build
import com.nexuscontroller.app.data.AppSettingsState
import com.nexuscontroller.app.data.ControllerProfile
import com.nexuscontroller.app.data.LocalControllerRepository
import com.nexuscontroller.app.input.ControllerInputState
import com.nexuscontroller.app.input.HapticsEngine
import com.nexuscontroller.app.input.HapticsSettings
import com.nexuscontroller.app.input.SensitivityEngine
import com.nexuscontroller.app.input.StickSensitivityConfig
import com.nexuscontroller.app.protocol.NexusProtocolV1
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.DataInputStream
import java.io.DataOutputStream
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.UUID
import kotlin.math.roundToInt

data class DiscoveredHost(
    val hostId: String,
    val machineName: String,
    val ipAddress: String,
    val tcpPort: Int,
    val udpPort: Int,
    val requiresPin: Boolean,
    val activeSlots: Int,
    val maxSlots: Int
)

enum class ConnectionPhase {
    DISCONNECTED,
    DISCOVERING,
    PAIRING,
    CONNECTED,
    ERROR
}

data class SensorCapabilities(
    val hasVibrator: Boolean,
    val hasAmplitudeControl: Boolean,
    val vibratorActuators: Int,
    val hasGyroscope: Boolean,
    val hasAccelerometer: Boolean
)

data class NetworkSessionState(
    val phase: ConnectionPhase = ConnectionPhase.DISCONNECTED,
    val hostName: String = "",
    val hostIp: String = "",
    val assignedSlot: Int = -1,
    val sessionToken: Long = 0L,
    val rttMs: Double = 0.0,
    val packetsSent: Long = 0L,
    val transmitHz: Int = 120,
    val lastLargeMotor: Int = 0,
    val lastSmallMotor: Int = 0,
    val statusMessage: String = "Ready to connect",
    val logs: List<String> = emptyList()
)

class NexusClientManager(
    context: Context,
    val inputState: ControllerInputState
) {
    private val appContext = context.applicationContext
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val repository = LocalControllerRepository(appContext)
    val hapticsEngine = HapticsEngine(appContext)

    private val deviceId: String = getOrCreateStableDeviceId()
    private val deviceName: String = "${Build.MANUFACTURER} ${Build.MODEL}".trim()

    val sensorCapabilities: SensorCapabilities = detectCapabilities()

    private val _persistedState = MutableStateFlow(repository.load())
    val persistedState: StateFlow<LocalControllerRepository.PersistedState> = _persistedState.asStateFlow()

    private val _session = MutableStateFlow(NetworkSessionState())
    val session: StateFlow<NetworkSessionState> = _session.asStateFlow()

    private val _discoveredHosts = MutableStateFlow<List<DiscoveredHost>>(emptyList())
    val discoveredHosts: StateFlow<List<DiscoveredHost>> = _discoveredHosts.asStateFlow()

    private var txJob: Job? = null
    private var rxJob: Job? = null
    private var udpSocket: DatagramSocket? = null

    init {
        hapticsEngine.settings = activeProfile().haptics
        _session.value = _session.value.copy(transmitHz = _persistedState.value.appSettings.transmitHz)
    }

    fun updateAppSettings(transform: (AppSettingsState) -> AppSettingsState) {
        val st = _persistedState.value
        val updated = transform(st.appSettings)
        val next = st.copy(appSettings = updated)
        _persistedState.value = next
        _session.value = _session.value.copy(transmitHz = updated.transmitHz)
        repository.save(next)
    }

    fun activeProfile(): ControllerProfile {
        val st = _persistedState.value
        return st.profiles.firstOrDefault(st.activeProfileId) ?: st.profiles.first()
    }

    private fun List<ControllerProfile>.firstOrDefault(id: String): ControllerProfile? =
        firstOrNull { it.id == id }

    fun updateActiveProfile(transform: (ControllerProfile) -> ControllerProfile) {
        val st = _persistedState.value
        val cur = activeProfile()
        val updated = transform(cur)
        val nextList = st.profiles.map { if (it.id == updated.id) updated else it }
        val nextState = st.copy(profiles = nextList)
        _persistedState.value = nextState
        hapticsEngine.settings = updated.haptics
        repository.save(nextState)
    }

    fun selectProfile(profileId: String) {
        val st = _persistedState.value
        val next = st.copy(activeProfileId = profileId)
        _persistedState.value = next
        hapticsEngine.settings = activeProfile().haptics
        repository.save(next)
    }

    fun createProfile(name: String) {
        val st = _persistedState.value
        val created = activeProfile().copy(
            id = UUID.randomUUID().toString(),
            name = name.ifBlank { "Custom ${st.profiles.size + 1}" }
        )
        val next = st.copy(activeProfileId = created.id, profiles = st.profiles + created)
        _persistedState.value = next
        repository.save(next)
    }

    fun duplicateProfile(profileId: String) {
        val st = _persistedState.value
        val src = st.profiles.firstOrNull { it.id == profileId } ?: return
        val copy = src.copy(id = UUID.randomUUID().toString(), name = "${src.name} (Copy)")
        val next = st.copy(activeProfileId = copy.id, profiles = st.profiles + copy)
        _persistedState.value = next
        repository.save(next)
    }

    fun deleteProfile(profileId: String) {
        val st = _persistedState.value
        if (st.profiles.size <= 1) return
        val remaining = st.profiles.filterNot { it.id == profileId }
        val nextActive = if (st.activeProfileId == profileId) remaining.first().id else st.activeProfileId
        val next = st.copy(activeProfileId = nextActive, profiles = remaining)
        _persistedState.value = next
        hapticsEngine.settings = activeProfile().haptics
        repository.save(next)
    }

    fun exportActiveProfileJson(): String = repository.exportProfileJson(activeProfile())

    fun importProfileJson(raw: String): Result<ControllerProfile> = runCatching {
        val imported = repository.importProfileJson(raw)
        val st = _persistedState.value
        val next = st.copy(activeProfileId = imported.id, profiles = st.profiles + imported)
        _persistedState.value = next
        hapticsEngine.settings = imported.haptics
        repository.save(next)
        imported
    }

    fun updateLastHostIp(ip: String) {
        val st = _persistedState.value
        if (st.lastHostIp != ip) {
            val next = st.copy(lastHostIp = ip)
            _persistedState.value = next
            repository.save(next)
        }
    }

    fun discoverLanHosts() {
        scope.launch {
            appendLog("Scanning LAN on UDP ${NexusProtocolV1.DEFAULT_DISCOVERY_PORT}...")
            _session.value = _session.value.copy(
                phase = ConnectionPhase.DISCOVERING,
                statusMessage = "Searching local network..."
            )
            val found = linkedMapOf<String, DiscoveredHost>()
            try {
                DatagramSocket().use { socket ->
                    socket.broadcast = true
                    socket.soTimeout = 600

                    val reqJson = JSONObject().apply {
                        put("magic", "NEXUS_DISCOVER_V1")
                        put("protocolVersion", NexusProtocolV1.PROTOCOL_VERSION.toInt())
                        put("type", "DISCOVER_REQUEST")
                        put("deviceId", deviceId)
                        put("deviceName", deviceName)
                    }.toString().toByteArray(Charsets.UTF_8)

                    val broadcastAddr = InetAddress.getByName("255.255.255.255")
                    val packet = DatagramPacket(reqJson, reqJson.size, broadcastAddr, NexusProtocolV1.DEFAULT_DISCOVERY_PORT)
                    socket.send(packet)

                    val rxBuf = ByteArray(1024)
                    val rxPacket = DatagramPacket(rxBuf, rxBuf.size)
                    val deadline = System.currentTimeMillis() + 1800L
                    while (System.currentTimeMillis() < deadline) {
                        try {
                            socket.receive(rxPacket)
                            val json = JSONObject(String(rxPacket.data, 0, rxPacket.length, Charsets.UTF_8))
                            if (json.optString("magic") == "NEXUS_DISCOVER_V1" &&
                                json.optString("type") == "DISCOVER_RESPONSE"
                            ) {
                                val host = DiscoveredHost(
                                    hostId = json.optString("hostId"),
                                    machineName = json.optString("machineName", rxPacket.address.hostAddress ?: "Windows PC"),
                                    ipAddress = rxPacket.address.hostAddress ?: "",
                                    tcpPort = json.optInt("tcpPort", NexusProtocolV1.DEFAULT_PAIRING_TCP_PORT),
                                    udpPort = json.optInt("udpPort", NexusProtocolV1.DEFAULT_INPUT_UDP_PORT),
                                    requiresPin = json.optBoolean("requiresPin", true),
                                    activeSlots = json.optInt("activeSlots", 0),
                                    maxSlots = json.optInt("maxSlots", 4)
                                )
                                found[host.ipAddress] = host
                                _discoveredHosts.value = found.values.toList()
                            }
                        } catch (_: Exception) {
                            break
                        }
                    }
                }
                _session.value = _session.value.copy(
                    phase = if (_session.value.sessionToken != 0L) ConnectionPhase.CONNECTED else ConnectionPhase.DISCONNECTED,
                    statusMessage = if (found.isEmpty()) "No PCs found. Try Manual IP." else "Found ${found.size} PC(s)"
                )
                appendLog("Discovery finished: ${found.size} host(s) found.")
            } catch (ex: Exception) {
                _session.value = _session.value.copy(
                    phase = ConnectionPhase.ERROR,
                    statusMessage = "Discovery failed: ${ex.message}"
                )
                appendLog("Discovery error: ${ex.message}")
            }
        }
    }

    fun connectAndPair(
        hostIp: String,
        tcpPort: Int = NexusProtocolV1.DEFAULT_PAIRING_TCP_PORT,
        pinCode: String,
        hostName: String = hostIp
    ) {
        updateLastHostIp(hostIp)
        scope.launch {
            disconnectInternal(sendPacket = true)
            _session.value = _session.value.copy(
                phase = ConnectionPhase.PAIRING,
                statusMessage = "Pairing with $hostIp:$tcpPort..."
            )
            appendLog("Connecting TCP $hostIp:$tcpPort...")

            try {
                val pairResponse = withContext(Dispatchers.IO) {
                    performPairTcpRequest(hostIp, tcpPort, pinCode = pinCode, qrToken = null, connectTimeoutMs = 4000)
                }
                handlePairResponse(hostIp, hostName, pairResponse)
            } catch (ex: Exception) {
                _session.value = _session.value.copy(
                    phase = ConnectionPhase.ERROR,
                    statusMessage = "Connection failed: ${ex.message}"
                )
                appendLog("Connection failed: ${ex.message}")
            }
        }
    }

    fun connectWithQrPayload(payload: QrPairingPayload) {
        val candidates = payload.candidateIps()
        if (candidates.isEmpty()) {
            _session.value = _session.value.copy(
                phase = ConnectionPhase.ERROR,
                statusMessage = "QR code contains no valid PC IP addresses."
            )
            return
        }

        updateLastHostIp(payload.preferredIp)
        scope.launch {
            disconnectInternal(sendPacket = true)
            _session.value = _session.value.copy(
                phase = ConnectionPhase.PAIRING,
                statusMessage = "QR pairing with ${payload.machineName} (${payload.preferredIp})..."
            )
            appendLog("QR pairing with ${payload.machineName}, trying ${candidates.joinToString()}...")

            var lastEx: Exception? = null
            for (ip in candidates) {
                try {
                    val pairResponse = withContext(Dispatchers.IO) {
                        performPairTcpRequest(
                            hostIp = ip,
                            tcpPort = payload.tcpPort,
                            pinCode = "",
                            qrToken = payload.qrToken,
                            connectTimeoutMs = 1800
                        )
                    }
                    updateLastHostIp(ip)
                    handlePairResponse(ip, payload.machineName, pairResponse)
                    return@launch
                } catch (ex: Exception) {
                    lastEx = ex
                    appendLog("QR candidate $ip failed: ${ex.message}")
                }
            }

            _session.value = _session.value.copy(
                phase = ConnectionPhase.ERROR,
                statusMessage = "Could not reach ${payload.machineName} via QR (${lastEx?.message ?: "check Wi-Fi"})."
            )
        }
    }

    private fun performPairTcpRequest(
        hostIp: String,
        tcpPort: Int,
        pinCode: String,
        qrToken: String?,
        connectTimeoutMs: Int
    ): JSONObject = Socket().use { tcp ->
        tcp.connect(InetSocketAddress(hostIp, tcpPort), connectTimeoutMs)
        tcp.soTimeout = 5000
        val out = DataOutputStream(tcp.getOutputStream())
        val input = DataInputStream(tcp.getInputStream())

        val reqBytes = JSONObject().apply {
            put("protocolVersion", NexusProtocolV1.PROTOCOL_VERSION.toInt())
            put("type", "PAIR_REQUEST")
            put("deviceId", deviceId)
            put("deviceName", deviceName)
            put("appVersion", "1.0.0")
            put("pinCode", pinCode.trim())
            if (!qrToken.isNullOrBlank()) {
                put("qrToken", qrToken.trim())
            }
            put("rememberDevice", true)
        }.toString().toByteArray(Charsets.UTF_8)

        val lenBuf = ByteBuffer.allocate(4).order(ByteOrder.LITTLE_ENDIAN).putInt(reqBytes.size).array()
        out.write(lenBuf)
        out.write(reqBytes)
        out.flush()

        val respLenBuf = ByteArray(4)
        input.readFully(respLenBuf)
        val respLen = ByteBuffer.wrap(respLenBuf).order(ByteOrder.LITTLE_ENDIAN).int
        val respBytes = ByteArray(respLen)
        input.readFully(respBytes)
        JSONObject(String(respBytes, Charsets.UTF_8))
    }

    private fun handlePairResponse(hostIp: String, hostName: String, pairResponse: JSONObject) {
        val accepted = pairResponse.optBoolean("accepted", false)
        val reason = pairResponse.optString("reason", "Rejected")
        if (!accepted) {
            _session.value = _session.value.copy(
                phase = ConnectionPhase.ERROR,
                statusMessage = "Pairing rejected: $reason"
            )
            appendLog("Pairing rejected: $reason")
            return
        }

        val token = pairResponse.getLong("sessionToken")
        val slot = pairResponse.optInt("assignedSlot", 0)
        val udpPort = pairResponse.optInt("udpPort", NexusProtocolV1.DEFAULT_INPUT_UDP_PORT)

        startUdpSession(hostIp, udpPort, hostName, slot, token, reason)
    }

    private fun startUdpSession(
        hostIp: String,
        udpPort: Int,
        hostName: String,
        slot: Int,
        token: Long,
        reason: String
    ) {
        val socket = DatagramSocket()
        udpSocket = socket
        val remoteAddress = InetAddress.getByName(hostIp)

        _session.value = _session.value.copy(
            phase = ConnectionPhase.CONNECTED,
            hostName = hostName,
            hostIp = hostIp,
            assignedSlot = slot,
            sessionToken = token,
            packetsSent = 0L,
            statusMessage = reason
        )
        appendLog("Connected! Slot ${slot + 1}, UDP port $udpPort ($reason)")

        rxJob = scope.launch {
            val rxBytes = ByteArray(128)
            val rxPacket = DatagramPacket(rxBytes, rxBytes.size)
            while (isActive && !socket.isClosed) {
                try {
                    socket.receive(rxPacket)
                    val pong = NexusProtocolV1.tryReadHeartbeatPong(rxPacket.data, rxPacket.length)
                    if (pong != null && pong.sessionToken == token) {
                        val nowUs = System.nanoTime() / 1000L
                        val rttMs = ((nowUs - pong.echoedClientTimestampUs).coerceAtLeast(0L)) / 1000.0
                        _session.value = _session.value.copy(rttMs = rttMs)
                        continue
                    }

                    val rumble = NexusProtocolV1.tryReadRumbleFeedback(rxPacket.data, rxPacket.length)
                    if (rumble != null && rumble.sessionToken == token) {
                        hapticsEngine.applyPcRumble(rumble.largeMotor, rumble.smallMotor)
                        _session.value = _session.value.copy(
                            lastLargeMotor = rumble.largeMotor,
                            lastSmallMotor = rumble.smallMotor
                        )
                    }
                } catch (_: Exception) {
                    if (!isActive || socket.isClosed) break
                }
            }
        }

        txJob = scope.launch {
            val inputBuf = ByteBuffer.allocateDirect(NexusProtocolV1.INPUT_STATE_PACKET_SIZE)
            val inputArray = ByteArray(NexusProtocolV1.INPUT_STATE_PACKET_SIZE)
            val pingBuf = ByteBuffer.allocateDirect(NexusProtocolV1.HEARTBEAT_PING_PACKET_SIZE)
            val pingArray = ByteArray(NexusProtocolV1.HEARTBEAT_PING_PACKET_SIZE)

            var seq = 1
            var lastPingMs = 0L
            var sentCount = 0L
            var prevLx = 0f
            var prevLy = 0f
            var prevRx = 0f
            var prevRy = 0f

            while (isActive && !socket.isClosed) {
                try {
                    val hz = _session.value.transmitHz.coerceIn(30, 250)
                    val intervalMs = (1000L / hz).coerceAtLeast(4L)
                    val nowUs = System.nanoTime() / 1000L

                    val prof = activeProfile()
                    val snap = inputState.snapshot()

                    val (lx, ly) = SensitivityEngine.processStick(snap.leftStickX, snap.leftStickY, prof.leftStick, prevLx, prevLy)
                    val (rx, ry) = SensitivityEngine.processStick(snap.rightStickX, snap.rightStickY, prof.rightStick, prevRx, prevRy)
                    prevLx = lx; prevLy = ly; prevRx = rx; prevRy = ry

                    NexusProtocolV1.writeInputState(
                        buffer = inputBuf,
                        sessionToken = token,
                        sequenceNumber = seq++,
                        timestampUs = nowUs,
                        buttonsMask = snap.buttonsMask,
                        leftTrigger = snap.leftTriggerU16(),
                        rightTrigger = snap.rightTriggerU16(),
                        leftStickX = normToShort(lx),
                        leftStickY = normToShort(ly),
                        rightStickX = normToShort(rx),
                        rightStickY = normToShort(ry)
                    )
                    inputBuf.get(inputArray, 0, NexusProtocolV1.INPUT_STATE_PACKET_SIZE)
                    socket.send(DatagramPacket(inputArray, inputArray.size, remoteAddress, udpPort))
                    sentCount++

                    val nowMs = System.currentTimeMillis()
                    if (nowMs - lastPingMs >= 200L) {
                        lastPingMs = nowMs
                        NexusProtocolV1.writeHeartbeatPing(pingBuf, token, seq++, nowUs)
                        pingBuf.get(pingArray, 0, NexusProtocolV1.HEARTBEAT_PING_PACKET_SIZE)
                        socket.send(DatagramPacket(pingArray, pingArray.size, remoteAddress, udpPort))
                        _session.value = _session.value.copy(packetsSent = sentCount)
                    }

                    delay(intervalMs)
                } catch (ex: Exception) {
                    if (!isActive || socket.isClosed) break
                    appendLog("UDP TX error: ${ex.message}")
                    delay(100L)
                }
            }
        }
    }

    fun disconnect() {
        scope.launch {
            disconnectInternal(sendPacket = true)
            _session.value = _session.value.copy(
                phase = ConnectionPhase.DISCONNECTED,
                assignedSlot = -1,
                sessionToken = 0L,
                rttMs = 0.0,
                lastLargeMotor = 0,
                lastSmallMotor = 0,
                statusMessage = "Disconnected"
            )
            appendLog("Disconnected cleanly.")
        }
    }

    private fun disconnectInternal(sendPacket: Boolean) {
        hapticsEngine.stopAll()
        val current = _session.value
        val sock = udpSocket
        if (sendPacket && sock != null && !sock.isClosed && current.sessionToken != 0L && current.hostIp.isNotBlank()) {
            try {
                val discBuf = ByteBuffer.allocate(NexusProtocolV1.DISCONNECT_PACKET_SIZE)
                NexusProtocolV1.writeDisconnect(discBuf, current.sessionToken, 0, System.nanoTime() / 1000L)
                val bytes = ByteArray(NexusProtocolV1.DISCONNECT_PACKET_SIZE)
                discBuf.get(bytes)
                val host = InetAddress.getByName(current.hostIp)
                sock.send(DatagramPacket(bytes, bytes.size, host, NexusProtocolV1.DEFAULT_INPUT_UDP_PORT))
            } catch (_: Exception) {
            }
        }

        txJob?.cancel()
        rxJob?.cancel()
        txJob = null
        rxJob = null
        udpSocket?.close()
        udpSocket = null
        inputState.resetAll()
    }

    private fun getOrCreateStableDeviceId(): String {
        val prefs = appContext.getSharedPreferences("controller_identity", Context.MODE_PRIVATE)
        val existing = prefs.getString("device_id", null)
        if (!existing.isNullOrBlank()) return existing
        val created = UUID.randomUUID().toString()
        prefs.edit().putString("device_id", created).apply()
        return created
    }

    private fun detectCapabilities(): SensorCapabilities {
        val sm = appContext.getSystemService(Context.SENSOR_SERVICE) as? SensorManager
        return SensorCapabilities(
            hasVibrator = hapticsEngine.hasHardwareVibrator,
            hasAmplitudeControl = hapticsEngine.hasAmplitudeControl,
            vibratorActuators = hapticsEngine.actuatorCount,
            hasGyroscope = sm?.getDefaultSensor(Sensor.TYPE_GYROSCOPE) != null,
            hasAccelerometer = sm?.getDefaultSensor(Sensor.TYPE_ACCELEROMETER) != null
        )
    }

    private fun normToShort(v: Float): Short =
        (v.coerceIn(-1f, 1f) * 32767f).roundToInt().coerceIn(-32768, 32767).toShort()

    private fun appendLog(msg: String) {
        val updated = (listOf(msg) + _session.value.logs).take(60)
        _session.value = _session.value.copy(logs = updated)
    }
}

package com.nexuscontroller.app

import android.content.Context
import android.content.pm.ActivityInfo
import android.os.Bundle
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.core.splashscreen.SplashScreen.Companion.installSplashScreen
import com.nexuscontroller.app.input.ControllerInputState
import com.nexuscontroller.app.network.NexusClientManager
import com.nexuscontroller.app.ui.screens.AboutScreen
import com.nexuscontroller.app.ui.screens.AppRoute
import com.nexuscontroller.app.ui.screens.AppearanceScreen
import com.nexuscontroller.app.ui.screens.ConnectScreen
import com.nexuscontroller.app.ui.screens.ControllerScreen
import com.nexuscontroller.app.ui.screens.DiagnosticsScreen
import com.nexuscontroller.app.ui.screens.HapticsScreen
import com.nexuscontroller.app.ui.screens.HomeScreen
import com.nexuscontroller.app.ui.screens.HowToConnectScreen
import com.nexuscontroller.app.ui.screens.LayoutEditorScreen
import com.nexuscontroller.app.ui.screens.OnboardingGuideScreen
import com.nexuscontroller.app.ui.screens.ProfilesScreen
import com.nexuscontroller.app.ui.screens.SensitivityScreen
import com.nexuscontroller.app.ui.screens.SettingsScreen
import com.nexuscontroller.app.ui.theme.ControllerTheme

object NexusAppSession {
    @Volatile
    private var instance: NexusClientManager? = null

    fun getOrCreate(context: Context): NexusClientManager {
        return instance ?: synchronized(this) {
            instance ?: NexusClientManager(context.applicationContext, ControllerInputState()).also {
                instance = it
            }
        }
    }
}

class MainActivity : ComponentActivity() {

    private val clientManager: NexusClientManager by lazy {
        NexusAppSession.getOrCreate(applicationContext)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        installSplashScreen()
        super.onCreate(savedInstanceState)

        setContent {
            val persisted by clientManager.persistedState.collectAsState()
            val activeProf = persisted.profiles.firstOrNull { it.id == persisted.activeProfileId } ?: persisted.profiles.first()

            ControllerTheme(
                themeName = activeProf.themeName,
                customAccentHex = activeProf.customAccentHex
            ) {
                val backStack = remember {
                    mutableStateListOf(
                        if (persisted.appSettings.hasCompletedOnboarding) AppRoute.HOME else AppRoute.ONBOARDING
                    )
                }
                val currentRoute = backStack.lastOrNull() ?: AppRoute.HOME
                var lastHomeBackPressMs by remember { mutableLongStateOf(0L) }
                var lastControllerBackPressMs by remember { mutableLongStateOf(0L) }

                fun navigateTo(target: AppRoute) {
                    if (backStack.lastOrNull() != target) {
                        backStack.add(target)
                    }
                }

                fun navigateBack() {
                    if (backStack.size > 1) {
                        backStack.removeAt(backStack.lastIndex)
                    } else if (currentRoute != AppRoute.HOME) {
                        backStack[0] = AppRoute.HOME
                    }
                }

                // Intercept system Back button / gesture on every screen
                BackHandler(enabled = true) {
                    if (currentRoute == AppRoute.CONTROLLER) {
                        val now = System.currentTimeMillis()
                        if (now - lastControllerBackPressMs <= 2000L) {
                            navigateBack()
                        } else {
                            lastControllerBackPressMs = now
                            Toast.makeText(this@MainActivity, "Press back again to exit controller", Toast.LENGTH_SHORT).show()
                        }
                    } else if (backStack.size > 1) {
                        backStack.removeAt(backStack.lastIndex)
                    } else if (currentRoute != AppRoute.HOME) {
                        backStack[0] = AppRoute.HOME
                    } else {
                        val now = System.currentTimeMillis()
                        if (now - lastHomeBackPressMs <= 2000L) {
                            finish()
                        } else {
                            lastHomeBackPressMs = now
                            Toast.makeText(this@MainActivity, "Press back again to exit", Toast.LENGTH_SHORT).show()
                        }
                    }
                }

                LaunchedEffect(currentRoute) {
                    requestedOrientation = if (currentRoute == AppRoute.CONTROLLER || currentRoute == AppRoute.LAYOUT_EDITOR) {
                        ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
                    } else {
                        ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED
                    }
                }

                when (currentRoute) {
                    AppRoute.ONBOARDING -> OnboardingGuideScreen(
                        client = clientManager,
                        onFinish = {
                            if (backStack.size > 1) backStack.removeAt(backStack.lastIndex)
                            else backStack[0] = AppRoute.HOME
                        }
                    )
                    AppRoute.HOME -> HomeScreen(client = clientManager, onNavigate = { navigateTo(it) })
                    AppRoute.CONNECT -> ConnectScreen(
                        client = clientManager,
                        onBack = { navigateBack() },
                        onOpenGuide = { navigateTo(AppRoute.HOW_TO_CONNECT) },
                        onOpenController = { navigateTo(AppRoute.CONTROLLER) }
                    )
                    AppRoute.HOW_TO_CONNECT -> HowToConnectScreen(
                        client = clientManager,
                        onGoToConnect = { navigateTo(AppRoute.CONNECT) },
                        onBack = { navigateBack() }
                    )
                    AppRoute.CONTROLLER -> ControllerScreen(client = clientManager, onExit = { navigateBack() })
                    AppRoute.LAYOUT_EDITOR -> LayoutEditorScreen(client = clientManager, onBack = { navigateBack() })
                    AppRoute.PROFILES -> ProfilesScreen(client = clientManager, onBack = { navigateBack() })
                    AppRoute.SENSITIVITY -> SensitivityScreen(client = clientManager, onBack = { navigateBack() })
                    AppRoute.HAPTICS -> HapticsScreen(client = clientManager, onBack = { navigateBack() })
                    AppRoute.APPEARANCE -> AppearanceScreen(client = clientManager, onBack = { navigateBack() })
                    AppRoute.SETTINGS -> SettingsScreen(
                        client = clientManager,
                        onOpenGuide = { navigateTo(AppRoute.ONBOARDING) },
                        onBack = { navigateBack() }
                    )
                    AppRoute.DIAGNOSTICS -> DiagnosticsScreen(client = clientManager, onBack = { navigateBack() })
                    AppRoute.ABOUT -> AboutScreen(onBack = { navigateBack() })
                }
            }
        }
    }

    override fun onDestroy() {
        super.onDestroy()
        if (isFinishing) {
            clientManager.disconnect()
        }
    }
}

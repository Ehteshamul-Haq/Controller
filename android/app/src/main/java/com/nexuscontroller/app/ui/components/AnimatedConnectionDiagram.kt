package com.nexuscontroller.app.ui.components

import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.nexuscontroller.app.ui.theme.LocalControllerPalette

@Composable
fun AnimatedConnectionDiagram(modifier: Modifier = Modifier) {
    val palette = LocalControllerPalette.current
    val transition = rememberInfiniteTransition(label = "conn_flow")
    val progress by transition.animateFloat(
        initialValue = 0f,
        targetValue = 1f,
        animationSpec = infiniteRepeatable(
            animation = tween(durationMillis = 2200, easing = LinearEasing),
            repeatMode = RepeatMode.Restart
        ),
        label = "packet_progress"
    )
    val pulse by transition.animateFloat(
        initialValue = 0.35f,
        targetValue = 1f,
        animationSpec = infiniteRepeatable(
            animation = tween(durationMillis = 1100, easing = LinearEasing),
            repeatMode = RepeatMode.Reverse
        ),
        label = "wifi_pulse"
    )

    Column(
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(14.dp))
            .background(palette.bgCard)
            .border(1.dp, palette.borderSubtle, RoundedCornerShape(14.dp))
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp)
    ) {
        Text(
            "LIVE DATA FLOW DIAGRAM",
            fontSize = 10.5.sp,
            fontWeight = FontWeight.SemiBold,
            color = palette.textMuted
        )

        Canvas(
            modifier = Modifier
                .fillMaxWidth()
                .height(86.dp)
        ) {
            val w = size.width
            val cy = size.height * 0.52f
            val nodes = listOf(w * 0.12f, w * 0.37f, w * 0.63f, w * 0.88f)

            // Dashed connection track
            drawLine(
                color = palette.borderSubtle,
                start = Offset(nodes.first(), cy),
                end = Offset(nodes.last(), cy),
                strokeWidth = 4f,
                pathEffect = PathEffect.dashPathEffect(floatArrayOf(12f, 10f), 0f)
            )

            // Animated traveling packets (two phases)
            listOf(progress, (progress + 0.5f) % 1f).forEach { t ->
                val px = nodes.first() + (nodes.last() - nodes.first()) * t
                drawCircle(
                    color = palette.accentBright.copy(alpha = 0.28f),
                    radius = 12f,
                    center = Offset(px, cy)
                )
                drawCircle(
                    color = palette.accentBright,
                    radius = 5.5f,
                    center = Offset(px, cy)
                )
            }

            // Wi-Fi pulse ring on Router node
            drawCircle(
                color = palette.accent.copy(alpha = 0.35f * pulse),
                radius = 24f + 8f * pulse,
                center = Offset(nodes[1], cy),
                style = Stroke(width = 2.5f)
            )

            // Draw nodes
            nodes.forEachIndexed { idx, x ->
                val active = idx == 0 || idx == 3 || (progress > idx * 0.25f)
                drawCircle(
                    color = palette.bgElevated,
                    radius = 22f,
                    center = Offset(x, cy)
                )
                drawCircle(
                    color = if (active) palette.accentBright else palette.borderSubtle,
                    radius = 22f,
                    center = Offset(x, cy),
                    style = Stroke(width = 3f)
                )
            }
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            listOf(
                "1. Phone\nController",
                "2. Wi-Fi\nSame LAN",
                "3. PC App\nPort 42812",
                "4. Xbox 360\nVirtual Pad"
            ).forEach { label ->
                Text(
                    text = label,
                    fontSize = 10.5.sp,
                    lineHeight = 13.sp,
                    color = palette.textSecondary,
                    textAlign = TextAlign.Center,
                    modifier = Modifier.weight(1f)
                )
            }
        }
    }
}

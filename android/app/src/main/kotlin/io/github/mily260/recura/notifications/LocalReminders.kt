package io.github.mily260.recura.notifications

import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import androidx.work.Constraints
import androidx.work.CoroutineWorker
import androidx.work.ExistingPeriodicWorkPolicy
import androidx.work.ExistingWorkPolicy
import androidx.work.NetworkType
import androidx.work.OneTimeWorkRequestBuilder
import androidx.work.PeriodicWorkRequestBuilder
import androidx.work.WorkManager
import androidx.work.WorkerParameters
import io.github.mily260.recura.MainActivity
import io.github.mily260.recura.R
import io.github.mily260.recura.RecuraApplication
import io.github.mily260.recura.data.local.db.LocalNotificationLogEntity
import io.github.mily260.recura.data.local.db.toDto
import io.github.mily260.recura.domain.DueLocalReminder
import io.github.mily260.recura.domain.LocalReminderEvaluator
import io.github.mily260.recura.domain.LocalReminderKind
import io.github.mily260.recura.domain.MoneyFormat
import io.github.mily260.recura.domain.ReminderLogKey
import io.github.mily260.recura.widget.RecuraWidget
import java.time.LocalDate
import java.time.LocalTime
import java.util.concurrent.TimeUnit

const val EXTRA_SUBSCRIPTION_ID = "io.github.mily260.recura.extra.SUBSCRIPTION_ID"
private const val CHANNEL_ID_REMINDERS = "recura_reminders"
private const val PERIODIC_WORK_NAME = "recura_local_reminders_periodic"
private const val IMMEDIATE_WORK_NAME = "recura_local_reminders_now"

object LocalReminderScheduler {
    fun ensureNotificationChannel(context: Context) {
        val manager = context.getSystemService(NotificationManager::class.java) ?: return
        if (manager.getNotificationChannel(CHANNEL_ID_REMINDERS) != null) return
        val channel = NotificationChannel(
            CHANNEL_ID_REMINDERS,
            context.getString(R.string.notif_channel_name),
            NotificationManager.IMPORTANCE_DEFAULT,
        ).apply {
            description = context.getString(R.string.notif_channel_description)
        }
        manager.createNotificationChannel(channel)
    }

    fun schedulePeriodic(context: Context) {
        ensureNotificationChannel(context)
        val constraints = Constraints.Builder()
            .setRequiredNetworkType(NetworkType.CONNECTED)
            .build()
        val request = PeriodicWorkRequestBuilder<LocalReminderWorker>(6, TimeUnit.HOURS)
            .setConstraints(constraints)
            .build()
        WorkManager.getInstance(context).enqueueUniquePeriodicWork(
            PERIODIC_WORK_NAME,
            ExistingPeriodicWorkPolicy.UPDATE,
            request,
        )
    }

    fun cancelPeriodic(context: Context) {
        WorkManager.getInstance(context).cancelUniqueWork(PERIODIC_WORK_NAME)
        WorkManager.getInstance(context).cancelUniqueWork(IMMEDIATE_WORK_NAME)
    }

    fun runOnceNow(context: Context) {
        ensureNotificationChannel(context)
        val request = OneTimeWorkRequestBuilder<LocalReminderWorker>().build()
        WorkManager.getInstance(context).enqueueUniqueWork(
            IMMEDIATE_WORK_NAME,
            ExistingWorkPolicy.REPLACE,
            request,
        )
    }
}

class LocalReminderWorker(
    appContext: Context,
    workerParams: WorkerParameters,
) : CoroutineWorker(appContext, workerParams) {

    override suspend fun doWork(): Result {
        val app = applicationContext as? RecuraApplication ?: return Result.success()
        val container = app.container
        val snapshot = container.preferences.hydrate()

        // Keep the home-screen widget fresh even when local notifications are disabled.
        val signedIn = snapshot.serverConfig != null && container.preferences.getTokens() != null
        if (!signedIn) {
            LocalReminderScheduler.cancelPeriodic(applicationContext)
            RecuraWidget.updateAllWidgets(applicationContext)
            return Result.success()
        }
        try {
            container.ledgerRepository.refreshAll()
        } catch (ex: kotlinx.coroutines.CancellationException) {
            throw ex
        } catch (_: Exception) {
            // Fall back to existing Room cache when offline or unreachable.
        }
        RecuraWidget.updateAllWidgets(applicationContext)

        if (!snapshot.localRemindersEnabled) {
            return Result.success()
        }

        if (!hasNotificationPermission(applicationContext)) {
            return Result.success()
        }

        LocalReminderScheduler.ensureNotificationChannel(applicationContext)

        val nowMs = System.currentTimeMillis()
        val dao = container.database.cacheDao()
        dao.pruneNotificationLogsBefore(nowMs - NOTIFICATION_LOG_RETENTION_MS)
        val subscriptions = dao.getSubscriptionsOnce().map { it.toDto() }
        val paymentMethods = dao.getPaymentMethodsOnce().map { it.toDto() }
        val sentKeys = dao.getAllNotificationLogs().mapNotNull { row ->
            val date = runCatching { LocalDate.parse(row.targetDateIso) }.getOrNull() ?: return@mapNotNull null
            val kind = runCatching { LocalReminderKind.valueOf(row.kind) }.getOrNull() ?: return@mapNotNull null
            ReminderLogKey(row.entityId, date, kind)
        }.toSet()

        val preferredTime = runCatching { LocalTime.parse(snapshot.notifyTimeLocal) }
            .getOrElse { LocalTime.of(9, 0) }
        val due = LocalReminderEvaluator.evaluate(
            today = LocalDate.now(),
            nowTime = LocalTime.now(),
            preferredNotifyTime = preferredTime,
            subscriptions = subscriptions,
            paymentMethods = paymentMethods,
            alreadySent = sentKeys,
        )

        val manager = NotificationManagerCompat.from(applicationContext)

        for (reminder in due) {
            // Claim idempotency row BEFORE sending to guarantee zero duplicate alerts.
            val insertedId = dao.insertNotificationLogIgnore(
                LocalNotificationLogEntity(
                    entityId = reminder.key.entityId,
                    targetDateIso = reminder.key.targetDate.toString(),
                    kind = reminder.key.kind.name,
                    sentAtEpochMs = nowMs,
                ),
            )
            if (insertedId == -1L) continue
            postNotification(manager, reminder, privacyMode = snapshot.privacyMode)
        }

        return Result.success()
    }

    private fun postNotification(
        manager: NotificationManagerCompat,
        reminder: DueLocalReminder,
        privacyMode: Boolean,
    ) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
            ContextCompat.checkSelfPermission(
                applicationContext,
                Manifest.permission.POST_NOTIFICATIONS,
            ) != PackageManager.PERMISSION_GRANTED
        ) {
            return
        }

        val (title, body) = formatCopy(reminder, privacyMode)
        val tapIntent = Intent(applicationContext, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
            if (reminder.subscriptionId != null) {
                putExtra(EXTRA_SUBSCRIPTION_ID, reminder.subscriptionId)
            }
        }
        val notificationId = reminder.key.hashCode()
        val pendingIntent = PendingIntent.getActivity(
            applicationContext,
            notificationId,
            tapIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
        )

        val notification = NotificationCompat.Builder(applicationContext, CHANNEL_ID_REMINDERS)
            .setSmallIcon(R.drawable.ic_recura_monogram)
            .setContentTitle(title)
            .setContentText(body)
            .setPriority(NotificationCompat.PRIORITY_DEFAULT)
            .setAutoCancel(true)
            .setContentIntent(pendingIntent)
            .build()

        runCatching {
            manager.notify(notificationId, notification)
        }
    }

    private fun formatCopy(reminder: DueLocalReminder, privacyMode: Boolean): Pair<String, String> {
        val ctx = applicationContext
        val amountPart = if (reminder.amount != null && reminder.currency != null) {
            MoneyFormat.format(reminder.amount, reminder.currency, privacyMode = privacyMode)
        } else {
            ""
        }
        val timing = if (reminder.daysRemaining <= 0) {
            ctx.getString(R.string.dashboard_due_today)
        } else {
            ctx.getString(R.string.dashboard_due_in_days_format, reminder.daysRemaining)
        }

        return when (reminder.key.kind) {
            LocalReminderKind.Renewal -> {
                ctx.getString(R.string.notif_local_renewal_title, reminder.titleName) to
                    ctx.getString(R.string.notif_local_renewal_body, amountPart, timing)
            }
            LocalReminderKind.TrialEnding -> {
                ctx.getString(R.string.notif_local_trial_title, reminder.titleName) to
                    ctx.getString(R.string.notif_local_trial_body, timing, amountPart)
            }
            LocalReminderKind.CardExpiring -> {
                ctx.getString(R.string.notif_local_card_title, reminder.titleName) to
                    ctx.getString(R.string.notif_local_card_body, timing)
            }
            LocalReminderKind.UsageAudit -> {
                ctx.getString(R.string.notif_local_audit_title, reminder.titleName) to
                    ctx.getString(R.string.notif_local_audit_body, amountPart)
            }
        }
    }

    private fun hasNotificationPermission(context: Context): Boolean {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) return true
        return ContextCompat.checkSelfPermission(
            context,
            Manifest.permission.POST_NOTIFICATIONS,
        ) == PackageManager.PERMISSION_GRANTED
    }

    private companion object {
        const val NOTIFICATION_LOG_RETENTION_MS = 90L * 24L * 60L * 60L * 1000L
    }
}

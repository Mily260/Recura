package io.github.mily260.recura.data.local.db

import android.content.Context
import androidx.room.ColumnInfo
import androidx.room.Dao
import androidx.room.Database
import androidx.room.Entity
import androidx.room.Index
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.PrimaryKey
import androidx.room.Query
import androidx.room.Room
import androidx.room.RoomDatabase
import androidx.room.Transaction
import androidx.room.migration.Migration
import androidx.sqlite.db.SupportSQLiteDatabase
import io.github.mily260.recura.data.remote.CategoryDto
import io.github.mily260.recura.data.remote.PaymentMethodDto
import io.github.mily260.recura.data.remote.SubscriptionDto
import kotlinx.coroutines.flow.Flow
import java.math.BigDecimal
import java.time.LocalDate

@Entity(tableName = "cached_dashboard")
data class CachedDashboardEntity(
    @PrimaryKey val id: Int = SINGLETON_ID,
    val payloadJson: String,
    val priceChangesJson: String,
    val syncedAtEpochMs: Long,
) {
    companion object {
        const val SINGLETON_ID = 1
    }
}

@Entity(tableName = "cached_subscriptions")
data class CachedSubscriptionEntity(
    @PrimaryKey val id: String,
    val name: String,
    val notes: String?,
    val icon: String?,
    val catalogSlug: String?,
    val categoryId: String?,
    val categoryName: String?,
    val categoryColorHex: String?,
    val paymentMethodId: String?,
    val paymentMethodName: String?,
    val status: String,
    val amountText: String,
    val currency: String,
    val intervalUnit: String,
    val intervalCount: Int,
    val billingAnchorDateIso: String,
    val nextBillingDateIso: String,
    val trialEndDateIso: String?,
    val notifyDaysBefore: Int,
    val cancelUrl: String?,
    val createdAtIso: String,
    val updatedAtIso: String,
    val promoAmountText: String?,
    val promoEndsOnIso: String?,
    @ColumnInfo(defaultValue = "0")
    val isUnderReview: Boolean = false,
    val auditIntervalMonths: Int? = null,
    val lastAuditedAtIso: String? = null,
    val nextAuditDateIso: String? = null,
    val cancelledAtIso: String? = null,
)

@Entity(tableName = "cached_categories")
data class CachedCategoryEntity(
    @PrimaryKey val id: String,
    val name: String,
    val colorHex: String,
    val icon: String?,
    val updatedAtIso: String,
)

@Entity(tableName = "cached_payment_methods")
data class CachedPaymentMethodEntity(
    @PrimaryKey val id: String,
    val name: String,
    val type: String,
    val expiryMonth: Int?,
    val expiryYear: Int?,
    val updatedAtIso: String,
)

@Entity(tableName = "cached_calendar_months")
data class CachedCalendarMonthEntity(
    @PrimaryKey val yearMonth: String,
    val payloadJson: String,
    val syncedAtEpochMs: Long,
)

@Entity(
    tableName = "local_notification_logs",
    indices = [
        Index(
            value = ["entityId", "targetDateIso", "kind"],
            unique = true,
        ),
    ],
)
data class LocalNotificationLogEntity(
    @PrimaryKey(autoGenerate = true) val id: Long = 0,
    val entityId: String,
    val targetDateIso: String,
    val kind: String,
    val sentAtEpochMs: Long,
)

@Dao
interface RecuraCacheDao {
    @Query("SELECT * FROM cached_dashboard WHERE id = 1")
    fun observeDashboard(): Flow<CachedDashboardEntity?>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertDashboard(entity: CachedDashboardEntity)

    @Query("SELECT * FROM cached_subscriptions ORDER BY nextBillingDateIso ASC, name COLLATE NOCASE ASC")
    fun observeSubscriptions(): Flow<List<CachedSubscriptionEntity>>

    @Query("SELECT * FROM cached_subscriptions WHERE id = :id")
    fun observeSubscription(id: String): Flow<CachedSubscriptionEntity?>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun insertSubscriptions(items: List<CachedSubscriptionEntity>)

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertSubscription(item: CachedSubscriptionEntity)

    @Query("DELETE FROM cached_subscriptions WHERE id = :id")
    suspend fun deleteSubscriptionById(id: String)

    @Query("DELETE FROM cached_subscriptions")
    suspend fun clearSubscriptions()

    @Transaction
    suspend fun replaceSubscriptions(items: List<CachedSubscriptionEntity>) {
        clearSubscriptions()
        if (items.isNotEmpty()) insertSubscriptions(items)
    }

    @Query("SELECT * FROM cached_categories ORDER BY name COLLATE NOCASE ASC")
    fun observeCategories(): Flow<List<CachedCategoryEntity>>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun insertCategories(items: List<CachedCategoryEntity>)

    @Query("DELETE FROM cached_categories")
    suspend fun clearCategories()

    @Transaction
    suspend fun replaceCategories(items: List<CachedCategoryEntity>) {
        clearCategories()
        if (items.isNotEmpty()) insertCategories(items)
    }

    @Query("SELECT * FROM cached_payment_methods ORDER BY name COLLATE NOCASE ASC")
    fun observePaymentMethods(): Flow<List<CachedPaymentMethodEntity>>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun insertPaymentMethods(items: List<CachedPaymentMethodEntity>)

    @Query("DELETE FROM cached_payment_methods")
    suspend fun clearPaymentMethods()

    @Transaction
    suspend fun replacePaymentMethods(items: List<CachedPaymentMethodEntity>) {
        clearPaymentMethods()
        if (items.isNotEmpty()) insertPaymentMethods(items)
    }

    @Query("SELECT * FROM cached_calendar_months WHERE yearMonth = :yearMonth")
    fun observeCalendarMonth(yearMonth: String): Flow<CachedCalendarMonthEntity?>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsertCalendarMonth(entity: CachedCalendarMonthEntity)

    @Query("SELECT * FROM cached_dashboard WHERE id = 1")
    suspend fun getDashboardOnce(): CachedDashboardEntity?

    @Query("SELECT * FROM cached_subscriptions ORDER BY nextBillingDateIso ASC, name COLLATE NOCASE ASC")
    suspend fun getSubscriptionsOnce(): List<CachedSubscriptionEntity>

    @Query("SELECT * FROM cached_payment_methods ORDER BY name COLLATE NOCASE ASC")
    suspend fun getPaymentMethodsOnce(): List<CachedPaymentMethodEntity>

    @Query("SELECT * FROM local_notification_logs")
    suspend fun getAllNotificationLogs(): List<LocalNotificationLogEntity>

    @Insert(onConflict = OnConflictStrategy.IGNORE)
    suspend fun insertNotificationLogIgnore(entity: LocalNotificationLogEntity): Long
}

@Database(
    entities = [
        CachedDashboardEntity::class,
        CachedSubscriptionEntity::class,
        CachedCategoryEntity::class,
        CachedPaymentMethodEntity::class,
        CachedCalendarMonthEntity::class,
        LocalNotificationLogEntity::class,
    ],
    version = 2,
    exportSchema = false,
)
abstract class RecuraDatabase : RoomDatabase() {
    abstract fun cacheDao(): RecuraCacheDao

    companion object {
        val MIGRATION_1_2: Migration = object : Migration(1, 2) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL(
                    "ALTER TABLE cached_subscriptions ADD COLUMN isUnderReview INTEGER NOT NULL DEFAULT 0",
                )
                db.execSQL(
                    "ALTER TABLE cached_subscriptions ADD COLUMN auditIntervalMonths INTEGER",
                )
                db.execSQL(
                    "ALTER TABLE cached_subscriptions ADD COLUMN lastAuditedAtIso TEXT",
                )
                db.execSQL(
                    "ALTER TABLE cached_subscriptions ADD COLUMN nextAuditDateIso TEXT",
                )
                db.execSQL(
                    "ALTER TABLE cached_subscriptions ADD COLUMN cancelledAtIso TEXT",
                )
            }
        }

        fun create(context: Context): RecuraDatabase =
            Room.databaseBuilder(
                context.applicationContext,
                RecuraDatabase::class.java,
                "recura_cache.db",
            )
                .addMigrations(MIGRATION_1_2)
                .fallbackToDestructiveMigration(dropAllTables = true)
                .build()
    }
}

fun SubscriptionDto.toEntity(): CachedSubscriptionEntity = CachedSubscriptionEntity(
    id = id,
    name = name,
    notes = notes,
    icon = icon,
    catalogSlug = catalogSlug,
    categoryId = categoryId,
    categoryName = categoryName,
    categoryColorHex = categoryColorHex,
    paymentMethodId = paymentMethodId,
    paymentMethodName = paymentMethodName,
    status = status,
    amountText = amount.toPlainString(),
    currency = currency,
    intervalUnit = intervalUnit,
    intervalCount = intervalCount,
    billingAnchorDateIso = billingAnchorDate.toString(),
    nextBillingDateIso = nextBillingDate.toString(),
    trialEndDateIso = trialEndDate?.toString(),
    notifyDaysBefore = notifyDaysBefore,
    cancelUrl = cancelUrl,
    createdAtIso = createdAt,
    updatedAtIso = updatedAt,
    promoAmountText = promoAmount?.toPlainString(),
    promoEndsOnIso = promoEndsOn?.toString(),
    isUnderReview = isUnderReview,
    auditIntervalMonths = auditIntervalMonths,
    lastAuditedAtIso = lastAuditedAt,
    nextAuditDateIso = nextAuditDate?.toString(),
    cancelledAtIso = cancelledAt,
)

fun CachedSubscriptionEntity.toDto(): SubscriptionDto = SubscriptionDto(
    id = id,
    name = name,
    notes = notes,
    icon = icon,
    catalogSlug = catalogSlug,
    categoryId = categoryId,
    categoryName = categoryName,
    categoryColorHex = categoryColorHex,
    paymentMethodId = paymentMethodId,
    paymentMethodName = paymentMethodName,
    status = status,
    amount = BigDecimal(amountText),
    currency = currency,
    intervalUnit = intervalUnit,
    intervalCount = intervalCount,
    billingAnchorDate = LocalDate.parse(billingAnchorDateIso),
    nextBillingDate = LocalDate.parse(nextBillingDateIso),
    trialEndDate = trialEndDateIso?.let(LocalDate::parse),
    notifyDaysBefore = notifyDaysBefore,
    cancelUrl = cancelUrl,
    createdAt = createdAtIso,
    updatedAt = updatedAtIso,
    promoAmount = promoAmountText?.let(::BigDecimal),
    promoEndsOn = promoEndsOnIso?.let(LocalDate::parse),
    isUnderReview = isUnderReview,
    auditIntervalMonths = auditIntervalMonths,
    lastAuditedAt = lastAuditedAtIso,
    nextAuditDate = nextAuditDateIso?.let(LocalDate::parse),
    cancelledAt = cancelledAtIso,
)

fun CategoryDto.toEntity(): CachedCategoryEntity = CachedCategoryEntity(
    id = id,
    name = name,
    colorHex = colorHex,
    icon = icon,
    updatedAtIso = updatedAt,
)

fun CachedCategoryEntity.toDto(): CategoryDto = CategoryDto(
    id = id,
    name = name,
    colorHex = colorHex,
    icon = icon,
    updatedAt = updatedAtIso,
)

fun PaymentMethodDto.toEntity(): CachedPaymentMethodEntity = CachedPaymentMethodEntity(
    id = id,
    name = name,
    type = type,
    expiryMonth = expiryMonth,
    expiryYear = expiryYear,
    updatedAtIso = updatedAt,
)

fun CachedPaymentMethodEntity.toDto(): PaymentMethodDto = PaymentMethodDto(
    id = id,
    name = name,
    type = type,
    expiryMonth = expiryMonth,
    expiryYear = expiryYear,
    updatedAt = updatedAtIso,
)

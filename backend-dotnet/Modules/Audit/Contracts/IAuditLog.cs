namespace TailorFit.Modules.Audit.Contracts;

/// <summary>What an audit entry can be about. Other modules pass one of these when they record a change.</summary>
public static class AuditSubjectTypes
{
    public const string Tailor = "Tailor";
    public const string TailorMatchingSettings = "TailorMatchingSettings";
    public const string PricingRule = "PricingRule";
    public const string TaxRule = "TaxRule";
    public const string DeliveryTariff = "DeliveryTariff";
    public const string LegalDocument = "LegalDocument";
    public const string Guarantor = "Guarantor";
    public const string Blacklist = "Blacklist";
    public const string Rider = "Rider";
    public const string DeliveryTrip = "DeliveryTrip";
    public const string FreeTripGrant = "FreeTripGrant";
    public const string Voucher = "Voucher";
    public const string Payout = "Payout";
    public const string Refund = "Refund";
    public const string FabricInvoice = "FabricInvoice";
    public const string Order = "Order";
    public const string SupportTicket = "SupportTicket";
    public const string MeasurementReminder = "MeasurementReminder";
    public const string PremiumSettings = "PremiumSettings";
    public const string PremiumSubscription = "PremiumSubscription";
    public const string ScanQuota = "ScanQuota";
    public const string OnboardingSlide = "OnboardingSlide";
    public const string PopupCampaign = "PopupCampaign";
    public const string CustomerKyc = "CustomerKyc";
    public const string KycConfirmation = "KycConfirmation";
    public const string DesignReview = "DesignReview";

    /// <summary>What a tailor owes TailorFit (T29); the subject id is the tailor's user id.</summary>
    public const string TailorDebt = "TailorDebt";

    /// <summary>Account-level actions; for a broadcast the subject id is the target role.</summary>
    public const string User = "User";

    public static readonly IReadOnlyList<string> All = [Tailor, TailorMatchingSettings, PricingRule, TaxRule, DeliveryTariff, LegalDocument, Guarantor, Blacklist, Rider, DeliveryTrip, FreeTripGrant, Voucher, Payout, Refund, FabricInvoice, Order, SupportTicket, MeasurementReminder, PremiumSettings, PremiumSubscription, ScanQuota, TailorDebt, OnboardingSlide, PopupCampaign, CustomerKyc, KycConfirmation, DesignReview, User];

    /// <summary>The canonical spelling of a subject type, or null when the value is not one of <see cref="All"/>.</summary>
    public static string? Match(string? value) =>
        All.FirstOrDefault(t => t.Equals(value?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>The actions TailorFit writes today. Dotted, lower case, one per meaningful decision.</summary>
public static class AuditActions
{
    public const string TailorVerified = "tailor.verified";
    public const string TailorRejected = "tailor.rejected";
    public const string TailorAdminUpload = "tailor.admin_upload";
    public const string TailorMatchingSettingsChanged = "tailors.matching_settings_changed";
    public const string PricingRuleCreated = "pricing.rule_created";
    public const string PricingRuleRetired = "pricing.rule_retired";
    public const string TaxRuleCreated = "pricing.tax_rule_created";
    public const string TaxRuleRetired = "pricing.tax_rule_retired";
    public const string DeliveryTariffCreated = "pricing.delivery_tariff_created";
    public const string DeliveryTariffRetired = "pricing.delivery_tariff_retired";
    public const string DeliverySettingsChanged = "pricing.delivery_settings_changed";
    public const string LegalDocumentPublished = "legal.document_published";
    public const string NotificationBroadcast = "notification.broadcast";
    public const string GuarantorVerified = "guarantor.verified";
    public const string GuarantorRejected = "guarantor.rejected";
    public const string BlacklistAdded = "blacklist.added";
    public const string BlacklistRemoved = "blacklist.removed";
    public const string RiderVerified = "rider.verified";
    public const string RiderRejected = "rider.rejected";
    public const string DeliveryTripReassigned = "dispatch.trip_reassigned";
    public const string FreeTripsGranted = "pricing.free_trips_granted";
    public const string FreeTripsRevoked = "pricing.free_trips_revoked";
    public const string VoucherCreated = "pricing.voucher_created";
    public const string VoucherStopped = "pricing.voucher_stopped";
    public const string PayoutsFrozen = "payouts.frozen";
    public const string PayoutsUnfrozen = "payouts.unfrozen";
    public const string PayoutHeld = "payouts.held";
    public const string PayoutResumed = "payouts.resumed";
    public const string RefundIssued = "refunds.issued";
    public const string RefundRetried = "refunds.retried";
    public const string TailorAdvanceChanged = "payouts.tailor_advance_changed";
    public const string FabricInvoiceIssued = "fabric_invoice.issued";
    public const string FabricInvoicePaymentRecorded = "fabric_invoice.payment_recorded";
    public const string FabricInvoiceWaived = "fabric_invoice.waived";
    public const string OrderMovedByAdmin = "order.moved_by_admin";
    public const string FabricReturnPayoutsPaused = "order.fabric_return_payouts_paused";
    public const string FabricReturnClosed = "order.fabric_return_closed";
    public const string SupportTicketResolved = "support.ticket_resolved";
    public const string SupportTicketReopened = "support.ticket_reopened";
    public const string MeasurementReminderSettingsChanged = "measurement.reminder_settings_changed";
    public const string PremiumSettingsChanged = "premium.settings_changed";
    public const string PremiumSubscriptionSynced = "premium.subscription_synced";
    public const string ScanQuotaGranted = "scans.quota_granted";
    public const string ScanQuotaMonthlyLimitSet = "scans.monthly_limit_set";
    public const string ScanFaultConfirmed = "order.scan_fault_confirmed";
    public const string TailorDebtWaived = "payments.tailor_debt_waived";
    public const string TailorDebtPaymentRecorded = "payments.tailor_debt_payment_recorded";
    public const string OnboardingSlideSaved = "content.onboarding_saved";
    public const string OnboardingSlideDeleted = "content.onboarding_deleted";
    public const string PopupCampaignSaved = "content.popup_saved";
    public const string PopupCampaignDeleted = "content.popup_deleted";
    public const string CustomerKycVerified = "customer_kyc.verified";
    public const string CustomerKycRejected = "customer_kyc.rejected";
    public const string KycConfirmationUploaded = "kyc_confirmation.uploaded";
    public const string KycConfirmationRemoved = "kyc_confirmation.removed";
    public const string AdminStaffCreated = "admin_staff.created";
    public const string AdminStaffUpdated = "admin_staff.updated";
    public const string AdminStaffSuspended = "admin_staff.suspended";
    public const string ReviewModerated = "review.moderated";
    public const string ReviewDeleted = "review.deleted";
    public const string AdminStaffReactivated = "admin_staff.reactivated";
    public const string AdminStaffPasswordReset = "admin_staff.password_reset";

    public static readonly IReadOnlyList<string> All =
    [
        TailorVerified,
        TailorRejected,
        TailorAdminUpload,
        TailorMatchingSettingsChanged,
        PricingRuleCreated,
        PricingRuleRetired,
        TaxRuleCreated,
        TaxRuleRetired,
        DeliveryTariffCreated,
        DeliveryTariffRetired,
        DeliverySettingsChanged,
        LegalDocumentPublished,
        NotificationBroadcast,
        GuarantorVerified,
        GuarantorRejected,
        BlacklistAdded,
        BlacklistRemoved,
        RiderVerified,
        RiderRejected,
        DeliveryTripReassigned,
        FreeTripsGranted,
        FreeTripsRevoked,
        VoucherCreated,
        VoucherStopped,
        PayoutsFrozen,
        PayoutsUnfrozen,
        PayoutHeld,
        PayoutResumed,
        RefundIssued,
        RefundRetried,
        TailorAdvanceChanged,
        FabricInvoiceIssued,
        FabricInvoicePaymentRecorded,
        FabricInvoiceWaived,
        OrderMovedByAdmin,
        FabricReturnPayoutsPaused,
        FabricReturnClosed,
        SupportTicketResolved,
        SupportTicketReopened,
        PremiumSettingsChanged,
        PremiumSubscriptionSynced,
        ScanQuotaGranted,
        ScanQuotaMonthlyLimitSet,
        ScanFaultConfirmed,
        TailorDebtWaived,
        TailorDebtPaymentRecorded,
        OnboardingSlideSaved,
        OnboardingSlideDeleted,
        PopupCampaignSaved,
        PopupCampaignDeleted,
        CustomerKycVerified,
        CustomerKycRejected,
        KycConfirmationUploaded,
        KycConfirmationRemoved,
        AdminStaffCreated,
        AdminStaffUpdated,
        AdminStaffSuspended,
        AdminStaffReactivated,
        AdminStaffPasswordReset,
    ];
}

/// <summary>
/// How a module writes to the audit log. Call it only after the change it describes has been saved, so a failed
/// change never leaves an entry behind.
/// </summary>
public interface IAuditLog
{
    Task RecordAsync(
        string actorUserId,
        string action,
        string subjectType,
        string subjectId,
        string? details,
        CancellationToken ct = default);
}

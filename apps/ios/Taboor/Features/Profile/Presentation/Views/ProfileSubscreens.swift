import SwiftUI

// MARK: - Native Pushed View for Edit Profile

struct EditProfileView: View {
    let user: User?
    let onDismiss: () -> Void
    let onSaved: (User) -> Void

    @ObservedObject private var localization = LocalizationManager.shared
    @Environment(\.dismiss) private var dismiss

    @State private var fullName: String = ""
    @State private var phoneNumber: String = ""
    @State private var email: String = ""
    @State private var isSaving = false

    var body: some View {
        ScrollView(showsIndicators: false) {
            VStack(spacing: 20) {
                // Profile Avatar Photo
                VStack(spacing: 10) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 22, style: .continuous)
                            .fill(
                                LinearGradient(
                                    colors: [AppColors.teal, AppColors.deepTeal],
                                    startPoint: .topLeading,
                                    endPoint: .bottomTrailing
                                )
                            )
                            .frame(width: 82, height: 82)
                            .shadow(color: AppColors.teal.opacity(0.25), radius: 8, y: 3)

                        Image(systemName: "person.fill")
                            .font(.system(size: 40, weight: .semibold))
                            .foregroundColor(.white)
                    }

                    Text(localization.isArabic ? "تعديل صورة الحساب" : "Change Avatar")
                        .font(.app(12.5, .bold, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.teal)
                }
                .padding(.top, 14)

                // Input Card
                VStack(spacing: 16) {
                    // Full Name
                    VStack(alignment: .leading, spacing: 7) {
                        Text(localization.isArabic ? "الاسم بالكامل" : "Full Name")
                            .font(.app(13, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)

                        HStack(spacing: 10) {
                            Image(systemName: "person.fill")
                                .font(.system(size: 15))
                                .foregroundColor(AppColors.teal)
                                .frame(width: 20)

                            TextField(localization.isArabic ? "أدخل اسمك" : "Enter full name", text: $fullName)
                                .font(.app(14.5, .medium, isArabic: localization.isArabic))
                                .foregroundColor(AppColors.textPrimary)
                        }
                        .padding(.horizontal, 14)
                        .padding(.vertical, 13)
                        .background(Color(hex: 0xFBF9F5))
                        .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 14, style: .continuous)
                                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
                        )
                    }

                    // Phone Number
                    VStack(alignment: .leading, spacing: 7) {
                        Text(localization.isArabic ? "رقم الهاتف" : "Phone Number")
                            .font(.app(13, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)

                        HStack(spacing: 10) {
                            Image(systemName: "phone.fill")
                                .font(.system(size: 15))
                                .foregroundColor(AppColors.teal)
                                .frame(width: 20)

                            TextField(localization.isArabic ? "010 1234 5678" : "Phone", text: $phoneNumber)
                                .font(.inter(14.5, .medium))
                                .foregroundColor(AppColors.textPrimary)
                                .keyboardType(.phonePad)
                                .environment(\.layoutDirection, .leftToRight)
                        }
                        .padding(.horizontal, 14)
                        .padding(.vertical, 13)
                        .background(Color(hex: 0xFBF9F5))
                        .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 14, style: .continuous)
                                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
                        )
                    }

                    // Email (Read-only)
                    VStack(alignment: .leading, spacing: 7) {
                        HStack {
                            Text(localization.isArabic ? "البريد الإلكتروني" : "Email Address")
                                .font(.app(13, .bold, isArabic: localization.isArabic))
                                .foregroundColor(AppColors.textPrimary)

                            Spacer()

                            Text(localization.isArabic ? "للقراءة فقط" : "Read-only")
                                .font(.app(11, .medium, isArabic: localization.isArabic))
                                .foregroundColor(AppColors.textTertiary)
                        }

                        HStack(spacing: 10) {
                            Image(systemName: "envelope.fill")
                                .font(.system(size: 14))
                                .foregroundColor(AppColors.textTertiary)
                                .frame(width: 20)

                            Text(email.isEmpty ? "mohamed@taboor.com" : email)
                                .font(.inter(14, .regular))
                                .foregroundColor(AppColors.textSecondary)

                            Spacer()

                            Image(systemName: "lock.fill")
                                .font(.system(size: 12))
                                .foregroundColor(AppColors.textTertiary)
                        }
                        .padding(.horizontal, 14)
                        .padding(.vertical, 13)
                        .background(AppColors.subtleFill.opacity(0.45))
                        .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 14, style: .continuous)
                                .strokeBorder(AppColors.cardBorder.opacity(0.7), lineWidth: 1)
                        )
                    }
                }
                .padding(18)
                .background(Color.white)
                .clipShape(RoundedRectangle(cornerRadius: 22, style: .continuous))
                .overlay(
                    RoundedRectangle(cornerRadius: 22, style: .continuous)
                        .strokeBorder(AppColors.cardBorder, lineWidth: 1)
                )
                .shadow(color: Color.black.opacity(0.02), radius: 8, y: 2)

                // Save Changes CTA Button
                Button(action: saveProfile) {
                    HStack {
                        Spacer()
                        if isSaving {
                            ProgressView().tint(.white)
                        } else {
                            Text(localization.isArabic ? "حفظ التغييرات" : "Save Changes")
                                .font(.app(15, .bold, isArabic: localization.isArabic))
                                .foregroundColor(.white)
                        }
                        Spacer()
                    }
                    .padding(.vertical, 14)
                    .background(
                        LinearGradient(
                            colors: [AppColors.ink, AppColors.deepTeal],
                            startPoint: .leading,
                            endPoint: .trailing
                        )
                    )
                    .clipShape(RoundedRectangle(cornerRadius: 14))
                    .shadow(color: AppColors.ink.opacity(0.2), radius: 6, y: 2)
                }
                .disabled(isSaving || fullName.trimmingCharacters(in: .whitespaces).isEmpty)
                .buttonStyle(ScaleButtonStyle(scale: 0.98, pressedOpacity: 0.90))

                Spacer().frame(height: 40)
            }
            .padding(.horizontal, 20)
            .padding(.top, 14)
        }
        .background(AppColors.screenBackground.ignoresSafeArea())
        .navigationBarBackButtonHidden(true)
        .toolbar(.visible, for: .navigationBar)
        .toolbar {
            ToolbarItem(placement: .topBarLeading) {
                Button(action: {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    dismiss()
                    onDismiss()
                }) {
                    Image(systemName: localization.isArabic ? "chevron.right" : "chevron.left")
                        .font(.system(size: 16, weight: .bold))
                        .foregroundColor(AppColors.textPrimary)
                }
            }

            ToolbarItem(placement: .principal) {
                Text(localization.isArabic ? "تعديل البيانات الشخصية" : "Edit Profile")
                    .font(.app(17, .bold, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textPrimary)
            }
        }
        .onAppear {
            fullName = user?.fullName ?? "محمد أحمد"
            phoneNumber = user?.phoneNumber ?? "+20 101 234 5678"
            email = user?.email ?? "mohamed@taboor.com"
        }
    }

    private func saveProfile() {
        guard !fullName.trimmingCharacters(in: .whitespaces).isEmpty else { return }
        isSaving = true
        let updated = User(
            id: user?.id ?? "local-user",
            email: email,
            fullName: fullName,
            phoneNumber: phoneNumber,
            role: user?.role,
            token: user?.token
        )
        UserDefaultsManager.shared.save(updated, forKey: AppConstants.Storage.savedUser)
        UINotificationFeedbackGenerator().notificationOccurred(.success)
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) {
            isSaving = false
            onSaved(updated)
            dismiss()
            onDismiss()
        }
    }
}

// MARK: - Native Pushed View for Change Password

struct PasswordInputField: View {
    let placeholder: String
    @Binding var text: String
    @Binding var isVisible: Bool
    let icon: String
    let iconColor: Color

    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: icon)
                .font(.system(size: 15))
                .foregroundColor(iconColor)
                .frame(width: 20)

            ZStack(alignment: .leading) {
                // Secure Field
                SecureField(placeholder, text: $text)
                    .font(.system(size: 14.5, weight: .medium))
                    .foregroundColor(AppColors.textPrimary)
                    .textContentType(.password)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()
                    .environment(\.layoutDirection, .leftToRight)
                    .multilineTextAlignment(.leading)
                    .opacity(isVisible ? 0 : 1)
                    .allowsHitTesting(!isVisible)

                // Plain Text Field
                TextField(placeholder, text: $text)
                    .font(.system(size: 14.5, weight: .medium))
                    .foregroundColor(AppColors.textPrimary)
                    .textContentType(.password)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()
                    .environment(\.layoutDirection, .leftToRight)
                    .multilineTextAlignment(.leading)
                    .opacity(isVisible ? 1 : 0)
                    .allowsHitTesting(isVisible)
            }
            .frame(maxWidth: .infinity, alignment: .leading)

            Button(action: {
                UIImpactFeedbackGenerator(style: .light).impactOccurred()
                withAnimation(.easeInOut(duration: 0.15)) {
                    isVisible.toggle()
                }
            }) {
                Image(systemName: isVisible ? "eye.slash.fill" : "eye.fill")
                    .font(.system(size: 14))
                    .foregroundColor(AppColors.textTertiary)
                    .frame(width: 24, height: 24)
            }
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 13)
        .background(Color(hex: 0xFBF9F5))
        .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 14, style: .continuous)
                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
        )
    }
}

struct ChangePasswordView: View {
    let onDismiss: () -> Void

    @ObservedObject private var localization = LocalizationManager.shared
    @Environment(\.dismiss) private var dismiss

    @State private var currentPass = ""
    @State private var newPass = ""
    @State private var confirmPass = ""
    @State private var showCurrentPass = false
    @State private var showNewPass = false
    @State private var showConfirmPass = false
    @State private var errorMessage: String? = nil
    @State private var isUpdating = false

    var body: some View {
        ScrollView(showsIndicators: false) {
            VStack(spacing: 20) {
                // Fields Card
                VStack(spacing: 16) {
                    // Current Password
                    VStack(alignment: .leading, spacing: 7) {
                        Text(localization.isArabic ? "كلمة المرور الحالية" : "Current Password")
                            .font(.app(13, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)

                        PasswordInputField(
                            placeholder: localization.isArabic ? "أدخل كلمة المرور الحالية" : "Enter current password",
                            text: $currentPass,
                            isVisible: $showCurrentPass,
                            icon: "lock.shield.fill",
                            iconColor: AppColors.amber
                        )
                    }

                    // New Password
                    VStack(alignment: .leading, spacing: 7) {
                        Text(localization.isArabic ? "كلمة المرور الجديدة" : "New Password")
                            .font(.app(13, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)

                        PasswordInputField(
                            placeholder: localization.isArabic ? "كلمة المرور الجديدة" : "New password",
                            text: $newPass,
                            isVisible: $showNewPass,
                            icon: "key.fill",
                            iconColor: AppColors.teal
                        )
                    }

                    // Confirm New Password
                    VStack(alignment: .leading, spacing: 7) {
                        Text(localization.isArabic ? "تأكيد كلمة المرور الجديدة" : "Confirm New Password")
                            .font(.app(13, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)

                        PasswordInputField(
                            placeholder: localization.isArabic ? "تأكيد كلمة المرور" : "Confirm new password",
                            text: $confirmPass,
                            isVisible: $showConfirmPass,
                            icon: "checkmark.shield.fill",
                            iconColor: AppColors.teal
                        )
                    }

                    if let err = errorMessage {
                        HStack(spacing: 6) {
                            Image(systemName: "exclamationmark.triangle.fill")
                                .font(.system(size: 12))
                            Text(err)
                                .font(.app(12, .medium, isArabic: localization.isArabic))
                        }
                        .foregroundColor(AppColors.accentRed)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
                .padding(18)
                .background(Color.white)
                .clipShape(RoundedRectangle(cornerRadius: 22, style: .continuous))
                .overlay(RoundedRectangle(cornerRadius: 22, style: .continuous).strokeBorder(AppColors.cardBorder, lineWidth: 1))
                .shadow(color: Color.black.opacity(0.02), radius: 8, y: 2)

                // Update Button
                Button(action: updatePassword) {
                    HStack {
                        Spacer()
                        if isUpdating {
                            ProgressView().tint(.white)
                        } else {
                            Text(localization.isArabic ? "تحديث كلمة المرور" : "Update Password")
                                .font(.app(15, .bold, isArabic: localization.isArabic))
                                .foregroundColor(.white)
                        }
                        Spacer()
                    }
                    .padding(.vertical, 14)
                    .background(
                        LinearGradient(
                            colors: [AppColors.ink, AppColors.deepTeal],
                            startPoint: .leading,
                            endPoint: .trailing
                        )
                    )
                    .clipShape(RoundedRectangle(cornerRadius: 14))
                    .shadow(color: AppColors.ink.opacity(0.2), radius: 6, y: 2)
                }
                .disabled(isUpdating || currentPass.isEmpty || newPass.isEmpty)
                .buttonStyle(ScaleButtonStyle(scale: 0.98, pressedOpacity: 0.90))

                Spacer().frame(height: 40)
            }
            .padding(.horizontal, 20)
            .padding(.top, 14)
        }
        .background(AppColors.screenBackground.ignoresSafeArea())
        .navigationBarBackButtonHidden(true)
        .toolbar(.visible, for: .navigationBar)
        .toolbar {
            ToolbarItem(placement: .topBarLeading) {
                Button(action: {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    dismiss()
                    onDismiss()
                }) {
                    Image(systemName: localization.isArabic ? "chevron.right" : "chevron.left")
                        .font(.system(size: 16, weight: .bold))
                        .foregroundColor(AppColors.textPrimary)
                }
            }

            ToolbarItem(placement: .principal) {
                Text(localization.isArabic ? "تغيير كلمة المرور" : "Change Password")
                    .font(.app(17, .bold, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textPrimary)
            }
        }
    }

    private func updatePassword() {
        errorMessage = nil
        if newPass.count < 6 {
            errorMessage = localization.isArabic ? "كلمة المرور يجب أن لا تقل عن 6 أحرف" : "Password must be at least 6 characters"
            UINotificationFeedbackGenerator().notificationOccurred(.error)
            return
        }
        if newPass != confirmPass {
            errorMessage = localization.isArabic ? "كلمتا المرور غير متطابقتين" : "Passwords do not match"
            UINotificationFeedbackGenerator().notificationOccurred(.error)
            return
        }
        isUpdating = true
        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) {
            isUpdating = false
            UINotificationFeedbackGenerator().notificationOccurred(.success)
            dismiss()
            onDismiss()
        }
    }
}

// MARK: - Submodal Views

struct HelpCenterModalView: View {
    @ObservedObject private var localization = LocalizationManager.shared
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            ScrollView(showsIndicators: false) {
                VStack(alignment: .leading, spacing: 18) {
                    Text(localization.isArabic ? "الأسئلة الأكثر شيوعاً" : "Frequently Asked Questions")
                        .font(.app(16, .bold, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.textPrimary)

                    faqItem(
                        qAr: "كيف يعمل نظام الطابور الذكي في طابور؟",
                        qEn: "How does the smart queue work in Taboor?",
                        aAr: "يمكنك حجز دورك في أي عيادة أو مركز خدمة من أي مكان. يعرض التطبيق رقم تذكرتك وعدد المنتظرين أمامك والوقت التقديري، ويرسل لك إشعاراً عندما يقترب دورك.",
                        aEn: "You can book your ticket remotely. The app displays your live queue number, how many people are ahead, and alerts you when your turn is close."
                    )

                    faqItem(
                        qAr: "ماذا أفعل إذا تأخرت عن موعدي؟",
                        qEn: "What happens if I'm running late?",
                        aAr: "يمكنك استخدام زر 'تأجيل الدور (+15 دقيقة)' في شاشة طابوري لتأخير دورك بسهولة ودون أن تفقد حجزك.",
                        aEn: "You can tap 'Postpone (+15m)' in the My Queue tab to push your turn back without having to re-book."
                    )

                    faqItem(
                        qAr: "كيف أتواصل مع الدعم الفني؟",
                        qEn: "How to contact customer support?",
                        aAr: "فريق دعم طابور متاح 24/7 عبر البريد الإلكتروني support@taboor.app أو عبر واتساب.",
                        aEn: "Taboor support is available 24/7 via support@taboor.app or via WhatsApp."
                    )
                }
                .padding(20)
            }
            .background(AppColors.screenBackground.ignoresSafeArea())
            .navigationTitle(localization.isArabic ? "المساعدة والدعم" : "Help & Support")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarTrailing) {
                    Button(action: {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        dismiss()
                    }) {
                        Image(systemName: "xmark")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(AppColors.textSecondary)
                    }
                }
            }
        }
    }

    private func faqItem(qAr: String, qEn: String, aAr: String, aEn: String) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(localization.isArabic ? qAr : qEn)
                .font(.app(14, .bold, isArabic: localization.isArabic))
                .foregroundColor(AppColors.textPrimary)

            Text(localization.isArabic ? aAr : aEn)
                .font(.app(12.5, .regular, isArabic: localization.isArabic))
                .foregroundColor(AppColors.textSecondary)
                .lineSpacing(3)
        }
        .padding(16)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Color.white)
        .clipShape(RoundedRectangle(cornerRadius: 16))
        .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(AppColors.cardBorder, lineWidth: 1))
    }
}

struct PrivacyTermsModalView: View {
    @ObservedObject private var localization = LocalizationManager.shared
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            ScrollView(showsIndicators: false) {
                VStack(alignment: .leading, spacing: 16) {
                    Text(localization.isArabic ? "سياسة الخصوصية واستخدام البيانات" : "Privacy Policy & Terms")
                        .font(.app(16, .bold, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.textPrimary)

                    Text(localization.isArabic
                         ? "نحن في طابور نحترم خصوصيتك بالكامل. جميع بياناتك الشخصية وبيانات الطوابير والموقع الجغرافي محمية ومشفرة وفق أعلى معايير الأمان الدولية، ولا تتم مشاركتها مع أي أطراف خارجية."
                         : "At Taboor, we respect your privacy. All your personal data, queue entries, and location information are encrypted and protected following the highest global security standards.")
                        .font(.app(13, .regular, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.textSecondary)
                        .lineSpacing(4)
                }
                .padding(20)
            }
            .background(AppColors.screenBackground.ignoresSafeArea())
            .navigationTitle(localization.isArabic ? "الشروط والخصوصية" : "Terms & Privacy")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarTrailing) {
                    Button(action: {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        dismiss()
                    }) {
                        Image(systemName: "xmark")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(AppColors.textSecondary)
                    }
                }
            }
        }
    }
}

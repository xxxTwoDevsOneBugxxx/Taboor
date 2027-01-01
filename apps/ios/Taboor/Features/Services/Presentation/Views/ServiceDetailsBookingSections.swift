import SwiftUI
import MapKit

extension ServiceDetailsView {
// MARK: - 4.5 Booking Mode Section (Live Queue vs Scheduled Appointment Slots)
    var bookingModeSection: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Text(localization.isArabic ? "طريقة الحجز" : "Booking Method")
                    .font(.app(14, .bold, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textPrimary)

                Spacer()

                Text(bookingMode == .liveQueue
                     ? (localization.isArabic ? "طابور فوري لحظي" : "Instant Live Queue")
                     : (localization.isArabic ? "موعد محدد بالساعة" : "Scheduled Slot"))
                    .font(.app(11.5, .medium, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.teal)
            }

            // Segmented Picker
            HStack(spacing: 8) {
                // Option 1: Live Queue
                Button(action: {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                        bookingMode = .liveQueue
                    }
                }) {
                    HStack(spacing: 6) {
                        Image(systemName: "bolt.fill")
                            .font(.system(size: 13, weight: .bold))
                        Text(localization.isArabic ? "طابور فوري (الآن)" : "Live Queue (Now)")
                            .font(.app(12.5, .bold, isArabic: localization.isArabic))
                    }
                    .foregroundColor(bookingMode == .liveQueue ? .white : AppColors.textPrimary)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 10)
                    .background(
                        bookingMode == .liveQueue
                            ? AppColors.teal
                            : Color.black.opacity(colorScheme == .dark ? 0.2 : 0.05)
                    )
                    .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                }

                // Option 2: Scheduled Slot
                Button(action: {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                        bookingMode = .scheduled
                        if selectedSlot == nil {
                            selectedSlot = availableSlots.first(where: { !$0.isBooked })
                        }
                    }
                }) {
                    HStack(spacing: 6) {
                        Image(systemName: "calendar.badge.clock")
                            .font(.system(size: 13, weight: .bold))
                        Text(localization.isArabic ? "موعد مسبق مجدول" : "Schedule Ahead")
                            .font(.app(12.5, .bold, isArabic: localization.isArabic))
                    }
                    .foregroundColor(bookingMode == .scheduled ? .white : AppColors.textPrimary)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 10)
                    .background(
                        bookingMode == .scheduled
                            ? AppColors.teal
                            : Color.black.opacity(colorScheme == .dark ? 0.2 : 0.05)
                    )
                    .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                }
            }

            if bookingMode == .scheduled {
                scheduledSlotPickerView
                    .transition(.opacity.combined(with: .move(edge: .top)))
            } else {
                HStack(spacing: 8) {
                    Image(systemName: "sparkles")
                        .font(.system(size: 13))
                        .foregroundColor(AppColors.amber)

                    Text(localization.isArabic
                         ? "يتم إصدار رقم دور فوري ويتم حساب وقت وصولك بالـ GPS تلقائياً"
                         : "Instant queue ticket issued with live GPS arrival estimate")
                        .font(.app(11.5, .medium, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.textSecondary)
                }
                .padding(.top, 2)
            }
        }
        .padding(14)
        .background(AppColors.cardBackground)
        .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 18, style: .continuous)
                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
        )
    }

    var scheduledSlotPickerView: some View {
        VStack(alignment: .leading, spacing: 12) {
            Divider()

            // 1. Day Selector Pills (اليوم / غداً / بعد غد)
            HStack(spacing: 8) {
                dayPill(index: 0, titleAr: "اليوم", titleEn: "Today")
                dayPill(index: 1, titleAr: "غداً", titleEn: "Tomorrow")
                dayPill(index: 2, titleAr: "بعد غد", titleEn: "In 2 Days")
            }

            // Notice about capacity
            HStack(spacing: 6) {
                Image(systemName: "info.circle.fill")
                    .font(.system(size: 11))
                    .foregroundColor(AppColors.textSecondary)
                Text(localization.isArabic
                     ? "المواعيد المكتملة غير متاحة • تم تمييز أقرب ميعاد متاح ⭐"
                     : "Booked slots disabled • Closest open slot highlighted ⭐")
                    .font(.app(11, .regular, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textSecondary)
            }

            // 2. Time Slots Grid
            LazyVGrid(columns: [
                GridItem(.flexible(), spacing: 8),
                GridItem(.flexible(), spacing: 8),
                GridItem(.flexible(), spacing: 8),
                GridItem(.flexible(), spacing: 8)
            ], spacing: 8) {
                ForEach(availableSlots) { slot in
                    slotButton(slot: slot)
                }
            }
        }
    }

    func dayPill(index: Int, titleAr: String, titleEn: String) -> some View {
        Button(action: {
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
            withAnimation(.spring(response: 0.3, dampingFraction: 0.75)) {
                selectedDayIndex = index
                let daySlots = slots(for: index)
                selectedSlot = daySlots.first(where: { !$0.isBooked && $0.isRecommended }) ?? daySlots.first(where: { !$0.isBooked })
            }
        }) {
            Text(localization.isArabic ? titleAr : titleEn)
                .font(.app(11.5, .bold, isArabic: localization.isArabic))
                .foregroundColor(selectedDayIndex == index ? AppColors.teal : AppColors.textSecondary)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 7)
                .background(
                    selectedDayIndex == index
                        ? AppColors.softTeal
                        : Color.black.opacity(colorScheme == .dark ? 0.2 : 0.04)
                )
                .clipShape(Capsule())
                .overlay(
                    Capsule()
                        .strokeBorder(selectedDayIndex == index ? AppColors.teal.opacity(0.3) : AppColors.cardBorder, lineWidth: 1)
                )
        }
    }

    func slotButton(slot: AppointmentSlot) -> some View {
        Button(action: {
            if slot.isBooked {
                UINotificationFeedbackGenerator().notificationOccurred(.warning)
                return
            }
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
            withAnimation(.spring(response: 0.3, dampingFraction: 0.75)) {
                selectedSlot = slot
            }
        }) {
            VStack(spacing: 2) {
                Text(localization.isArabic ? slot.time : slot.timeEn)
                    .font(.app(11, .bold, isArabic: localization.isArabic))
                    .strikethrough(slot.isBooked, color: Color.gray.opacity(0.6))

                if slot.isBooked {
                    Text(localization.isArabic ? "مكتمل" : "Full")
                        .font(.app(8.5, .bold, isArabic: localization.isArabic))
                        .foregroundColor(Color.gray)
                } else if slot.isRecommended {
                    Text(localization.isArabic ? "أقرب متاح ⭐" : "Nearest ⭐")
                        .font(.app(8.5, .bold, isArabic: localization.isArabic))
                        .foregroundColor(selectedSlot?.id == slot.id ? .white : AppColors.teal)
                } else {
                    Text(localization.isArabic ? "متاح" : "Open")
                        .font(.app(8.5, .regular, isArabic: localization.isArabic))
                        .foregroundColor(selectedSlot?.id == slot.id ? .white.opacity(0.85) : AppColors.accentGreen)
                }
            }
            .frame(maxWidth: .infinity)
            .padding(.vertical, 7)
            .background(
                slot.isBooked
                    ? Color.gray.opacity(colorScheme == .dark ? 0.15 : 0.08)
                    : (selectedSlot?.id == slot.id
                        ? AppColors.teal
                        : (slot.isRecommended
                            ? AppColors.teal.opacity(colorScheme == .dark ? 0.2 : 0.1)
                            : Color.white))
            )
            .foregroundColor(
                slot.isBooked
                    ? Color.gray.opacity(0.7)
                    : (selectedSlot?.id == slot.id ? .white : AppColors.textPrimary)
            )
            .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .strokeBorder(
                        slot.isBooked
                            ? Color.clear
                            : (selectedSlot?.id == slot.id
                                ? AppColors.teal
                                : (slot.isRecommended ? AppColors.teal.opacity(0.4) : AppColors.cardBorder)),
                        lineWidth: 1
                    )
            )
        }
    }

    // MARK: - Floating Bottom Action Bar
    var hasExistingTicket: Bool {
        dataService.hasActiveTicket(for: place.id)
    }

    var bottomActionBar: some View {
        VStack(spacing: 0) {
            HStack(spacing: 16) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(bookingMode == .scheduled
                         ? (localization.isArabic ? "الموعد المختار" : "Selected Slot")
                         : (localization.isArabic ? "الانتظار المتوقع" : "Expected Wait"))
                        .font(.app(11, .regular, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.textSecondary)

                    if bookingMode == .scheduled {
                        let activeTime = selectedSlot?.time ?? (availableSlots.first(where: { !$0.isBooked })?.time ?? "")
                        let dayName = selectedDayIndex == 0 ? (localization.isArabic ? "اليوم" : "Today") : (selectedDayIndex == 1 ? (localization.isArabic ? "غداً" : "Tomorrow") : (localization.isArabic ? "بعد غد" : "In 2 days"))
                        HStack(spacing: 5) {
                            Text(dayName)
                                .font(.app(13, .bold, isArabic: localization.isArabic))
                                .foregroundColor(AppColors.amber)
                            Text("•")
                                .foregroundColor(AppColors.textSecondary)
                            Text(activeTime)
                                .font(.scaledSystem(size: 16, weight: .black, design: .rounded))
                                .foregroundColor(AppColors.teal)
                        }
                    } else {
                        HStack(spacing: 4) {
                            Text("~\(currentBranch.estWaitMinutes)")
                                .font(.scaledSystem(size: 20, weight: .black, design: .rounded))
                                .foregroundColor(AppColors.teal)
                            Text(localization.isArabic ? "دقيقة" : "mins")
                                .font(.app(13, .bold, isArabic: localization.isArabic))
                                .foregroundColor(AppColors.textPrimary)
                        }
                    }
                }

                Spacer()

                Button(action: handleJoinQueue) {
                    HStack(spacing: 8) {
                        if isJoining {
                            ProgressView()
                                .tint(.white)
                        } else if hasExistingTicket {
                            Image(systemName: "checkmark.circle.fill")
                                .font(.system(size: 14, weight: .bold))
                            Text(localization.isArabic ? "عرض تذكرتك الحالية" : "View Active Ticket")
                                .font(.app(13.5, .bold, isArabic: localization.isArabic))
                        } else {
                            Image(systemName: bookingMode == .scheduled ? "calendar.badge.plus" : "ticket.fill")
                                .font(.system(size: 14, weight: .bold))

                            Text(bookingMode == .scheduled
                                 ? (localization.isArabic ? "تأكيد حجز الموعد" : "Confirm Appointment")
                                 : (localization.isArabic ? "انضم للطابور الآن" : "Join Queue Now"))
                                .font(.app(14, .bold, isArabic: localization.isArabic))
                        }
                    }
                    .foregroundColor(.white)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 14)
                    .background(hasExistingTicket ? AppColors.ink : AppColors.teal)
                    .clipShape(Capsule())
                    .shadow(color: (hasExistingTicket ? AppColors.ink : AppColors.teal).opacity(0.35), radius: 10, y: 4)
                }
                .disabled(isJoining)
            }
            .padding(.horizontal, 20)
            .padding(.vertical, 14)
            .background(.ultraThinMaterial)
            .overlay(
                Rectangle()
                    .fill(AppColors.cardBorder)
                    .frame(height: 1),
                alignment: .top
            )
        }
    }

    // MARK: - Ticket Success Sheet
    var ticketSuccessSheet: some View {
        VStack(spacing: 20) {
            HStack {
                Spacer()
                SheetCloseButton {
                    showSuccessModal = false
                    dismiss()
                }
            }
            .padding(.top, 16)
            .padding(.horizontal, 4)

            ZStack {
                Circle()
                    .fill(AppColors.teal.opacity(0.14))
                    .frame(width: 76, height: 76)

                Image(systemName: "checkmark.circle.fill")
                    .font(.system(size: 48))
                    .foregroundColor(AppColors.teal)
                    .symbolEffect(.bounce)
            }

            VStack(spacing: 6) {
                Text(bookingMode == .scheduled
                     ? (localization.isArabic ? "تم حجز موعدك بنجاح! 📅" : "Appointment Booked! 📅")
                     : (localization.isArabic ? "تم حجز دورك بنجاح! 🎉" : "Ticket Issued Successfully! 🎉"))
                    .font(.app(20, .bold, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textPrimary)

                Text(localization.isArabic
                     ? "رقم الحجز في \(place.nameAr)"
                     : "Your booking at \(place.name)")
                    .font(.app(14, .regular, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textSecondary)
            }

            // Ticket Number Capsule
            VStack(spacing: 6) {
                Text(bookingMode == .scheduled
                     ? (localization.isArabic ? "رقم الحجز المؤكد" : "Booking Number")
                     : (localization.isArabic ? "رقم التذكرة" : "Ticket Number"))
                    .font(.app(12, .medium, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textSecondary)

                Text("#\(issuedTicketNumber)")
                    .font(.scaledSystem(size: 46, weight: .black, design: .rounded))
                    .foregroundColor(AppColors.teal)

                if bookingMode == .scheduled {
                    let dayName = selectedDayIndex == 0 ? (localization.isArabic ? "اليوم" : "Today") : (selectedDayIndex == 1 ? (localization.isArabic ? "غداً" : "Tomorrow") : (localization.isArabic ? "بعد غد" : "In 2 days"))
                    let slotTime = selectedSlot?.time ?? (availableSlots.first(where: { !$0.isBooked })?.time ?? "04:00 م")
                    Text(localization.isArabic
                         ? "الموعد: \(dayName) الساعة \(slotTime) • تم التثبيت"
                         : "Date: \(dayName) at \(slotTime) • Confirmed")
                        .font(.app(13.5, .bold, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.teal)
                } else {
                    Text(localization.isArabic
                         ? "أمامك \(currentBranch.waiting) في الانتظار — جهز نفسك قبل الموعد"
                         : "\(currentBranch.waiting) people ahead — please arrive on time")
                        .font(.app(12, .medium, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.amber)
                }
            }
            .padding(.horizontal, 32)
            .padding(.vertical, 18)
            .frame(maxWidth: .infinity)
            .background(AppColors.cardBackground)
            .clipShape(RoundedRectangle(cornerRadius: 20, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 20, style: .continuous)
                    .strokeBorder(AppColors.teal.opacity(0.3), lineWidth: 1.5)
            )

            // Primary Button to View Ticket in Queue Tab
            Button(action: {
                UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                showSuccessModal = false
                onQueueJoined()
                QueueDataService.shared.navigateToQueueTab()
                dismiss()
            }) {
                Text(localization.isArabic ? "عرض تذكرتي في طابوري" : "View My Ticket in Queue")
                    .font(.app(15, .bold, isArabic: localization.isArabic))
                    .foregroundColor(.white)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 14)
                    .background(AppColors.teal)
                    .clipShape(Capsule())
            }

            // Secondary: Share Ticket with Family / Friends Button
            Button(action: {
                let shareTicketObj = dataService.activeTicket ?? UserTicket(
                    ticketNumber: issuedTicketNumber,
                    serviceName: place.name,
                    serviceNameAr: place.nameAr,
                    branchLabel: currentBranch.label,
                    branchLabelAr: currentBranch.labelAr,
                    counterLabel: "Counter 2",
                    counterLabelAr: "شباك رقم 2",
                    waitingAhead: currentBranch.waiting,
                    estMinutes: currentBranch.estWaitMinutes,
                    currentServing: "A-10",
                    progress: 0.15,
                    isActive: true
                )
                ShareTicketHelper.shareTicket(shareTicketObj, isArabic: localization.isArabic)
            }) {
                HStack(spacing: 6) {
                    Image(systemName: "square.and.arrow.up")
                        .font(.system(size: 13, weight: .bold))

                    Text(localization.isArabic ? "مشاركة التذكرة مع العائلة أو الأصدقاء" : "Share Ticket with Family / Friends")
                        .font(.app(13.5, .bold, isArabic: localization.isArabic))
                }
                .foregroundColor(AppColors.teal)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 12)
                .background(AppColors.softTeal)
                .clipShape(Capsule())
            }
            .padding(.bottom, 16)
        }
        .padding(.horizontal, 24)
        .presentationDetents([.fraction(0.65)])
        .presentationDragIndicator(.visible)
    }

    func handleJoinQueue() {
        if hasExistingTicket {
            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
            showAlreadyBookedAlert = true
            return
        }

        if dataService.activeTickets.count >= 3 {
            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
            showMaxTicketsAlert = true
            return
        }

        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
        isJoining = true

        Task {
            try? await Task.sleep(nanoseconds: 500_000_000)
            let dateStr = selectedDayIndex == 0 ? (localization.isArabic ? "اليوم" : "Today") : (selectedDayIndex == 1 ? (localization.isArabic ? "غداً" : "Tomorrow") : (localization.isArabic ? "بعد غد" : "In 2 days"))
            let timeStr = selectedSlot?.time ?? (availableSlots.first(where: { !$0.isBooked })?.time ?? "04:00 م")

            let ticket = dataService.joinQueue(
                place: place,
                branch: currentBranch,
                bookingType: bookingMode,
                scheduledDate: bookingMode == .scheduled ? dateStr : nil,
                scheduledTime: bookingMode == .scheduled ? timeStr : nil
            )

            await MainActor.run {
                isJoining = false
                issuedTicketNumber = ticket.ticketNumber
                UINotificationFeedbackGenerator().notificationOccurred(.success)
                showSuccessModal = true
            }
        }
    }

    func openInAppleMaps() {
        let lat = currentBranch.lat
        let lng = currentBranch.lng
        if let url = URL(string: "http://maps.apple.com/?daddr=\(lat),\(lng)") {
            UIApplication.shared.open(url)
        }
    }
}

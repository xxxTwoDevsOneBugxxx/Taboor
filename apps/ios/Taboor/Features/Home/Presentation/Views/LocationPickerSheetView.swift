import SwiftUI
import MapKit

// MARK: - Interactive Apple Map Location Picker Sheet (Uber / Careem / Apple HIG)
public struct LocationPickerSheetView: View {
    @Binding var selectedLocation: String
    @Environment(\.dismiss) private var dismiss
    @Environment(\.colorScheme) private var colorScheme
    @ObservedObject private var localization = LocalizationManager.shared

    struct DistrictLocation: Identifiable {
        let id = UUID()
        let nameAr: String
        let nameEn: String
        let cityAr: String
        let cityEn: String
        let latitude: Double
        let longitude: Double

        var coordinate: CLLocationCoordinate2D {
            CLLocationCoordinate2D(latitude: latitude, longitude: longitude)
        }
    }

    private static let districts: [DistrictLocation] = [
        // 1. Port Said & Port Fouad (بورسعيد وبورفؤاد)
        DistrictLocation(nameAr: "بورسعيد، شارع طرح البحر (حي الشرق)", nameEn: "Port Said, Tarh El-Bahr (Sharq)", cityAr: "بورسعيد", cityEn: "Port Said", latitude: 31.2635, longitude: 32.3060),
        DistrictLocation(nameAr: "بورسعيد، شارع الجمهورية و٢٣ يوليو", nameEn: "Port Said, El-Gomhouria & 23rd July", cityAr: "بورسعيد", cityEn: "Port Said", latitude: 31.2580, longitude: 32.2880),
        DistrictLocation(nameAr: "بورفؤاد، الميدان الرئيسي", nameEn: "Port Fouad, Main Square", cityAr: "بورفؤاد", cityEn: "Port Fouad", latitude: 31.2485, longitude: 32.3210),

        // 2. Damietta & Ras El Bar (دمياط ورأس البر)
        DistrictLocation(nameAr: "دمياط الجديدة، شارع الصعيدي والحي الأول", nameEn: "New Damietta, El Saidi St & 1st District", cityAr: "دمياط", cityEn: "Damietta", latitude: 31.4365, longitude: 31.6650),
        DistrictLocation(nameAr: "دمياط، كورنيش النيل وميدان الساعة", nameEn: "Damietta, Nile Corniche & Saa Sq", cityAr: "دمياط", cityEn: "Damietta", latitude: 31.4175, longitude: 31.8144),
        DistrictLocation(nameAr: "رأس البر، شارع النيل ومنطقة اللسان", nameEn: "Ras El Bar, Nile St & El Lessan", cityAr: "دمياط", cityEn: "Damietta", latitude: 31.5150, longitude: 31.8280),

        // 3. Alexandria (الإسكندرية)
        DistrictLocation(nameAr: "الإسكندرية، سموحة وميدان فيكتور عمانويل", nameEn: "Alexandria, Smouha - Victor Emmanuel", cityAr: "الإسكندرية", cityEn: "Alexandria", latitude: 31.2156, longitude: 29.9553),
        DistrictLocation(nameAr: "الإسكندرية، سيدي جابر وطريق الجيش", nameEn: "Alexandria, Sidi Gaber - El Geish Way", cityAr: "الإسكندرية", cityEn: "Alexandria", latitude: 31.2210, longitude: 29.9440),
        DistrictLocation(nameAr: "الإسكندرية، ميامي وشارع جمال عبد الناصر", nameEn: "Alexandria, Miami - Gamal Abdel Nasser", cityAr: "الإسكندرية", cityEn: "Alexandria", latitude: 31.2680, longitude: 30.0050),
        DistrictLocation(nameAr: "الإسكندرية، محطة الرمل ووسط البلد", nameEn: "Alexandria, Mahatet El Raml - Downtown", cityAr: "الإسكندرية", cityEn: "Alexandria", latitude: 31.2005, longitude: 29.9010),

        // 4. Ismailia (الإسماعيلية)
        DistrictLocation(nameAr: "الإسماعيلية، شارع السلطان حسين (حي الإفرنج)", nameEn: "Ismailia, Sultan Hussein St (Al Afrang)", cityAr: "الإسماعيلية", cityEn: "Ismailia", latitude: 30.5965, longitude: 32.2715),
        DistrictLocation(nameAr: "الإسماعيلية، نمرة ٦ وطريق البلاجات", nameEn: "Ismailia, Nimra 6 - Balagat Rd", cityAr: "الإسماعيلية", cityEn: "Ismailia", latitude: 30.5890, longitude: 32.2910),

        // 5. Suez (السويس)
        DistrictLocation(nameAr: "السويس، بورتوفيق والكورنيش الجديد", nameEn: "Suez, Port Tawfiq - New Corniche", cityAr: "السويس", cityEn: "Suez", latitude: 29.9485, longitude: 32.5620),
        DistrictLocation(nameAr: "السويس، حي الأربعين وشارع الجيش", nameEn: "Suez, El Arbaeen - El Geish St", cityAr: "السويس", cityEn: "Suez", latitude: 29.9720, longitude: 32.5450),

        // 6. Mansoura (المنصورة / الدقهلية)
        DistrictLocation(nameAr: "المنصورة، المشاية السفلية وكورنيش النيل", nameEn: "Mansoura, Mashaya Sefleya - Nile Corniche", cityAr: "المنصورة", cityEn: "Mansoura", latitude: 31.0450, longitude: 31.3720),
        DistrictLocation(nameAr: "المنصورة، شارع الجيش وميدان المحطة", nameEn: "Mansoura, El Geish St & Station Sq", cityAr: "المنصورة", cityEn: "Mansoura", latitude: 31.0380, longitude: 31.3850),

        // 7. Tanta & Gharbia (طنطا / الغربية)
        DistrictLocation(nameAr: "طنطا، شارع الجيش ومنطقة الاستاد", nameEn: "Tanta, El Geish St - Stadium Area", cityAr: "طنطا", cityEn: "Tanta", latitude: 30.7950, longitude: 31.0020),
        DistrictLocation(nameAr: "طنطا، شارع النحاس مع البحر", nameEn: "Tanta, El Nahas with El Bahr St", cityAr: "طنطا", cityEn: "Tanta", latitude: 30.7870, longitude: 30.9960),

        // 8. Zagazig & Sharqia (الزقازيق والعاشر من رمضان)
        DistrictLocation(nameAr: "الزقازيق، حي القومية وشارع طلبة عويضة", nameEn: "Zagazig, Al Qawmeya - Tolba Oweida St", cityAr: "الزقازيق", cityEn: "Zagazig", latitude: 30.5920, longitude: 31.5050),
        DistrictLocation(nameAr: "العاشر من رمضان، الميدان الرئيسي وصيدناوي", nameEn: "10th of Ramadan, Central Commercial Area", cityAr: "العاشر من رمضان", cityEn: "10th of Ramadan", latitude: 30.3010, longitude: 31.7450),

        // 9. Upper Egypt (صعيد مصر)
        DistrictLocation(nameAr: "أسيوط، شارع النميس وميدان المحطة", nameEn: "Assiut, El Namees St & Station Sq", cityAr: "أسيوط", cityEn: "Assiut", latitude: 27.1850, longitude: 31.1890),
        DistrictLocation(nameAr: "أسيوط، كورنيش النيل وشارع الجمهورية", nameEn: "Assiut, Nile Corniche & Gomhouria", cityAr: "أسيوط", cityEn: "Assiut", latitude: 27.1920, longitude: 31.1960),
        DistrictLocation(nameAr: "المنيا، كورنيش النيل وميدان بالاس", nameEn: "Minya, Corniche & Palace Sq", cityAr: "المنيا", cityEn: "Minya", latitude: 28.1090, longitude: 30.7500),
        DistrictLocation(nameAr: "سوهاج، شارع ١٥ والكورنيش", nameEn: "Sohag, 15th St & Corniche", cityAr: "سوهاج", cityEn: "Sohag", latitude: 26.5560, longitude: 31.6950),
        DistrictLocation(nameAr: "قنا، ميدان الساعة وكورنيش النيل", nameEn: "Qena, Saa Sq & Corniche", cityAr: "قنا", cityEn: "Qena", latitude: 26.1640, longitude: 32.7260),
        DistrictLocation(nameAr: "الأقصر، شارع التليفزيون والكورنيش", nameEn: "Luxor, TV St & Corniche", cityAr: "الأقصر", cityEn: "Luxor", latitude: 25.6870, longitude: 32.6390),
        DistrictLocation(nameAr: "أسوان، كورنيش النيل وأطلس", nameEn: "Aswan, Nile Corniche & Atlas", cityAr: "أسوان", cityEn: "Aswan", latitude: 24.0889, longitude: 32.8998),
        DistrictLocation(nameAr: "الفيوم، ميدان المسلة وشارع البحر", nameEn: "Fayoum, Mesalla Sq & Bahr St", cityAr: "الفيوم", cityEn: "Fayoum", latitude: 29.3080, longitude: 30.8420),
        DistrictLocation(nameAr: "بني سويف، كورنيش النيل وعارف", nameEn: "Beni Suef, Corniche & Aref St", cityAr: "بني سويف", cityEn: "Beni Suef", latitude: 29.0740, longitude: 31.0970),

        // 10. Red Sea, Sinai & Coastal (البحر الأحمر وسيناء والساحل)
        DistrictLocation(nameAr: "الغردقة، الممشى السياحي ومارينا", nameEn: "Hurghada, Touristic Promenade & Marina", cityAr: "الغردقة", cityEn: "Hurghada", latitude: 27.1890, longitude: 33.8260),
        DistrictLocation(nameAr: "الغردقة، حي الكوثر وشارع الشيراتون", nameEn: "Hurghada, El Kawthar & Sheraton Rd", cityAr: "الغردقة", cityEn: "Hurghada", latitude: 27.2020, longitude: 33.8320),
        DistrictLocation(nameAr: "شرم الشيخ، خليج نعمة والممشى", nameEn: "Sharm El Sheikh, Naama Bay & Promenade", cityAr: "شرم الشيخ", cityEn: "Sharm El Sheikh", latitude: 27.9158, longitude: 34.3299),
        DistrictLocation(nameAr: "العين السخنة، بورتو ومارينا وادي الدوم", nameEn: "Ain Sokhna, Porto & Dome Marina", cityAr: "العين السخنة", cityEn: "Ain Sokhna", latitude: 29.6020, longitude: 32.3250),
        DistrictLocation(nameAr: "العلمين الجديدة، الأبراج الشاطئية والداون تاون", nameEn: "New Alamein, Towers & Downtown", cityAr: "العلمين", cityEn: "New Alamein", latitude: 30.8350, longitude: 28.9550),
        DistrictLocation(nameAr: "مرسى مطروح، الكورنيش وشارع الإسكندرية", nameEn: "Marsa Matrouh, Corniche & Alex St", cityAr: "مرسى مطروح", cityEn: "Marsa Matrouh", latitude: 31.3540, longitude: 27.2370),

        // 11. Delta & Lower Egypt (وسط وغرب الدلتا)
        DistrictLocation(nameAr: "كفر الشيخ، كورنيش كفر الشيخ والنبوي", nameEn: "Kafr El Sheikh, Corniche & Nabawy St", cityAr: "كفر الشيخ", cityEn: "Kafr El Sheikh", latitude: 31.1120, longitude: 30.9410),
        DistrictLocation(nameAr: "دمنهور، ميدان الساعة وعبد السلام الشاذلي", nameEn: "Damanhour, Saa Sq & Shazly St", cityAr: "دمنهور", cityEn: "Damanhour", latitude: 31.0420, longitude: 30.4710),
        DistrictLocation(nameAr: "بنها، كورنيش النيل ومنطقة الفلل", nameEn: "Banha, Nile Corniche & Villas", cityAr: "بنها", cityEn: "Banha", latitude: 30.4660, longitude: 31.1850),
        DistrictLocation(nameAr: "شبين الكوم، صبري أبو علم والجلاء", nameEn: "Shebin El Koum, Sabry Abu Alam St", cityAr: "شبين الكوم", cityEn: "Shebin El Koum", latitude: 30.5520, longitude: 31.0110),
        DistrictLocation(nameAr: "المحلة الكبرى، شكري القوتلي وميدان البندر", nameEn: "El Mahalla, Shoukry Kowatly St", cityAr: "المحلة الكبرى", cityEn: "El Mahalla", latitude: 30.9700, longitude: 31.1650),

        // 11. Greater Cairo & Giza (القاهرة الكبرى والجيزة)
        DistrictLocation(nameAr: "المعادي، شارع النصر واللاسلكي", nameEn: "Maadi, El-Nasr St & Laselky", cityAr: "القاهرة", cityEn: "Cairo", latitude: 29.9602, longitude: 31.2569),
        DistrictLocation(nameAr: "مدينة نصر، عباس العقاد ومكرم عبيد", nameEn: "Nasr City, Abbas El-Akkad & Makram", cityAr: "القاهرة", cityEn: "Cairo", latitude: 30.0561, longitude: 31.3414),
        DistrictLocation(nameAr: "التجمع الخامس، شارع التسعين الشمالي والجنوبي", nameEn: "New Cairo, North & South 90th St", cityAr: "القاهرة الجديدة", cityEn: "New Cairo", latitude: 30.0197, longitude: 31.4289),
        DistrictLocation(nameAr: "مصر الجديدة، الكوربة والميرغني", nameEn: "Heliopolis, Korba & Merghany", cityAr: "القاهرة", cityEn: "Cairo", latitude: 30.0898, longitude: 31.3285),
        DistrictLocation(nameAr: "وسط البلد، ميدان طلعت حرب وقصر النيل", nameEn: "Downtown, Talaat Harb & Qasr El Nil", cityAr: "القاهرة", cityEn: "Cairo", latitude: 30.0480, longitude: 31.2395),
        DistrictLocation(nameAr: "الزمالك، شارع ٢٦ يوليو والبرازيل", nameEn: "Zamalek, 26th July & Brazil St", cityAr: "القاهرة", cityEn: "Cairo", latitude: 30.0610, longitude: 31.2210),
        DistrictLocation(nameAr: "الشيخ زايد، وصلة دهشور وأركان بلازا", nameEn: "Sheikh Zayed, Dahshur Link & Arkan", cityAr: "الجيزة", cityEn: "Giza", latitude: 30.0468, longitude: 30.9850),
        DistrictLocation(nameAr: "٦ أكتوبر، المحور المركزي وميدان الحصري", nameEn: "6th of October, Central Axis & Hosary", cityAr: "الجيزة", cityEn: "Giza", latitude: 29.9725, longitude: 30.9542),
        DistrictLocation(nameAr: "الدقي والمهندسين، شارع مصدق وجامعة الدول", nameEn: "Dokki & Mohandessin, Mossadak & Gameat Dowal", cityAr: "الجيزة", cityEn: "Giza", latitude: 30.0384, longitude: 31.2114)
    ]

    @State private var cameraPosition: MapCameraPosition = .region(
        MKCoordinateRegion(
            center: CLLocationCoordinate2D(latitude: 29.9602, longitude: 31.2569),
            span: MKCoordinateSpan(latitudeDelta: 0.018, longitudeDelta: 0.018)
        )
    )

    @State private var activeDistrictName: String = "المعادي، شارع النصر"
    @State private var activeCityName: String = "القاهرة"
    @State private var activeLatitude: Double = 29.9602
    @State private var activeLongitude: Double = 31.2569
    @State private var searchQuery: String = ""
    @State private var isGpsPulsing: Bool = false

    private var filteredDistricts: [DistrictLocation] {
        if searchQuery.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            return Self.districts
        }
        return Self.districts.filter {
            $0.nameAr.localizedCaseInsensitiveContains(searchQuery) ||
            $0.nameEn.localizedCaseInsensitiveContains(searchQuery) ||
            $0.cityAr.localizedCaseInsensitiveContains(searchQuery) ||
            $0.cityEn.localizedCaseInsensitiveContains(searchQuery)
        }
    }

    public var body: some View {
        NavigationStack {
            ZStack {
                // 1. Interactive Apple Map (Optimized Flat Elevation)
                Map(position: $cameraPosition) {
                    Marker(
                        activeDistrictName,
                        systemImage: "figure.walk",
                        coordinate: CLLocationCoordinate2D(latitude: activeLatitude, longitude: activeLongitude)
                    )
                    .tint(AppColors.teal)
                }
                .mapStyle(.standard(elevation: .flat))
                .mapControlVisibility(.hidden)
                .ignoresSafeArea(edges: .bottom)

                // 2. Central Floating Overlay & Controls
                VStack(spacing: 12) {
                    // Search Bar over Map
                    HStack(spacing: 10) {
                        Image(systemName: "magnifyingglass")
                            .font(.system(size: 15, weight: .semibold))
                            .foregroundColor(Color(UIColor.secondaryLabel))

                        TextField(localization.isArabic ? "ابحث عن منطقة، شارع، علامة مميزة..." : "Search area, street, landmark...", text: $searchQuery)
                            .font(.app(14, .regular, isArabic: localization.isArabic))

                        if !searchQuery.isEmpty {
                            Button(action: { searchQuery = "" }) {
                                Image(systemName: "xmark.circle.fill")
                                    .foregroundColor(Color(UIColor.tertiaryLabel))
                            }
                            .accessibilityLabel(localization.isArabic ? "مسح البحث" : "Clear search")
                        }
                    }
                    .padding(.horizontal, 14)
                    .padding(.vertical, 11)
                    .background(.ultraThinMaterial)
                    .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14, style: .continuous)
                            .strokeBorder(Color.white.opacity(0.35), lineWidth: 0.8)
                    )
                    .shadow(color: .black.opacity(0.08), radius: 8, x: 0, y: 3)
                    .padding(.horizontal, 16)
                    .padding(.top, 8)

                    // Quick Area Chips Horizontal Scroll with Lazy Loading for High Performance
                    ScrollView(.horizontal, showsIndicators: false) {
                        LazyHStack(spacing: 8) {
                            ForEach(filteredDistricts) { district in
                                let isSelected = activeDistrictName == (localization.isArabic ? district.nameAr : district.nameEn)
                                Button(action: {
                                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                                    withAnimation(.easeInOut(duration: 0.35)) {
                                        activeDistrictName = localization.isArabic ? district.nameAr : district.nameEn
                                        activeCityName = localization.isArabic ? district.cityAr : district.cityEn
                                        activeLatitude = district.latitude
                                        activeLongitude = district.longitude
                                        cameraPosition = .region(
                                            MKCoordinateRegion(
                                                center: district.coordinate,
                                                span: MKCoordinateSpan(latitudeDelta: 0.018, longitudeDelta: 0.018)
                                            )
                                        )
                                    }
                                }) {
                                    HStack(spacing: 6) {
                                        if isSelected {
                                            Circle()
                                                .fill(Color.white)
                                                .frame(width: 6, height: 6)
                                        }
                                        Text(localization.isArabic ? district.nameAr : district.nameEn)
                                            .font(.app(12.5, isSelected ? .bold : .medium, isArabic: localization.isArabic))
                                    }
                                    .foregroundColor(isSelected ? .white : AppColors.textPrimary)
                                    .padding(.horizontal, 14)
                                    .padding(.vertical, 8)
                                    .background(isSelected ? AppColors.teal : AppColors.cardBackground)
                                    .clipShape(Capsule())
                                    .overlay(
                                        Capsule()
                                            .strokeBorder(isSelected ? Color.clear : Color(UIColor.separator).opacity(0.2), lineWidth: 0.8)
                                    )
                                    .shadow(color: .black.opacity(isSelected ? 0.15 : 0.04), radius: 4, x: 0, y: 2)
                                }
                                .buttonStyle(ScaleButtonStyle(scale: 0.95, pressedOpacity: 0.85))
                            }
                        }
                        .padding(.horizontal, 16)
                    }

                    Spacer()

                    // Floating GPS Re-Center Button
                    HStack {
                        Spacer()
                        Button(action: {
                            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                            isGpsPulsing = true
                            UserLocationService.shared.resetToGps()
                            let coord = UserLocationService.shared.effectiveCoordinate
                            withAnimation(.spring(response: 0.45, dampingFraction: 0.8)) {
                                activeLatitude = coord.latitude
                                activeLongitude = coord.longitude
                                activeDistrictName = UserLocationService.shared.currentAddress
                                activeCityName = UserLocationService.shared.currentArea
                                cameraPosition = .region(
                                    MKCoordinateRegion(
                                        center: coord,
                                        span: MKCoordinateSpan(latitudeDelta: 0.018, longitudeDelta: 0.018)
                                    )
                                )
                            }
                        }) {
                            ZStack {
                                Circle()
                                    .fill(AppColors.cardBackground)
                                    .frame(width: 46, height: 46)
                                    .shadow(color: .black.opacity(0.12), radius: 6, x: 0, y: 3)
                                    .overlay(
                                        Circle()
                                            .strokeBorder(Color(UIColor.separator).opacity(0.2), lineWidth: 0.8)
                                    )

                                Image(systemName: "location.fill")
                                    .font(.system(size: 19, weight: .bold))
                                    .foregroundColor(AppColors.teal)
                            }
                        }
                        .buttonStyle(ScaleButtonStyle(scale: 0.92, pressedOpacity: 0.85))
                        .padding(.trailing, 16)
                    }

                    // Bottom Confirmation Card (Uber / Careem Style)
                    VStack(spacing: 14) {
                        HStack(spacing: 12) {
                            ZStack {
                                RoundedRectangle(cornerRadius: 12, style: .continuous)
                                    .fill(AppColors.teal.opacity(0.12))
                                    .frame(width: 44, height: 44)

                                Image(systemName: "mappin.and.ellipse")
                                    .font(.system(size: 20, weight: .bold))
                                    .foregroundColor(AppColors.teal)
                            }

                            VStack(alignment: .leading, spacing: 3) {
                                Text(activeDistrictName)
                                    .font(.app(16, .bold, isArabic: localization.isArabic))
                                    .foregroundColor(AppColors.textPrimary)

                                Text("\(activeCityName) • " + (localization.isArabic ? "موقعك المحدد لأقرب الطوابير" : "Selected for nearest queues"))
                                    .font(.app(12, .medium, isArabic: localization.isArabic))
                                    .foregroundColor(AppColors.textSecondary)
                            }

                            Spacer()
                        }

                        // Primary Confirmation CTA
                        Button(action: {
                            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                            selectedLocation = activeDistrictName
                            UserLocationService.shared.setCustomLocation(
                                coordinate: CLLocationCoordinate2D(latitude: activeLatitude, longitude: activeLongitude),
                                areaName: activeDistrictName
                            )
                            dismiss()
                        }) {
                            HStack(spacing: 8) {
                                Image(systemName: "checkmark")
                                    .font(.system(size: 14, weight: .bold))
                                Text(localization.isArabic ? "تأكيد هذا الموقع" : "Confirm Location")
                                    .font(.app(15, .bold, isArabic: localization.isArabic))
                            }
                            .foregroundColor(.white)
                            .frame(maxWidth: .infinity)
                            .frame(height: 50)
                            .background(
                                LinearGradient(
                                    colors: [AppColors.teal, AppColors.deepTeal],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
                            .shadow(color: AppColors.teal.opacity(0.35), radius: 8, x: 0, y: 4)
                        }
                        .buttonStyle(ScaleButtonStyle(scale: 0.98, pressedOpacity: 0.9))
                    }
                    .padding(18)
                    .background(AppColors.cardBackground)
                    .clipShape(RoundedRectangle(cornerRadius: 22, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 22, style: .continuous)
                            .strokeBorder(Color(UIColor.separator).opacity(colorScheme == .dark ? 0.35 : 0.15), lineWidth: 0.8)
                    )
                    .shadow(color: .black.opacity(colorScheme == .dark ? 0.3 : 0.08), radius: 12, x: 0, y: 4)
                    .padding(.horizontal, 16)
                    .padding(.bottom, 12)
                }
            }
            .navigationTitle(localization.isArabic ? "تحديد الموقع على الخريطة" : "Pin Location on Map")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button(localization.isArabic ? "إلغاء" : "Cancel") {
                        dismiss()
                    }
                }
            }
            .onAppear {
                isGpsPulsing = true
                activeDistrictName = selectedLocation
                let currentCoord = UserLocationService.shared.effectiveCoordinate
                activeLatitude = currentCoord.latitude
                activeLongitude = currentCoord.longitude
                cameraPosition = .region(
                    MKCoordinateRegion(
                        center: currentCoord,
                        span: MKCoordinateSpan(latitudeDelta: 0.025, longitudeDelta: 0.025)
                    )
                )
            }
        }
        .presentationDetents([.large])
        .presentationDragIndicator(.visible)
    }
}

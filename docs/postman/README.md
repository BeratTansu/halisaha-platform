# Postman collection

`halisaha.postman_collection.json` API'nin uçtan uca akışını (kayıt → saha → maç → arama → başvuru → maç sonrası → davet ve listelerim → oturum → konumlar ve web uygulaması → maç ekranlarının alanları → organizatör ekranları → kadro düzeni ve +1'ler → profil, parola ve hesap silme → ilan çözümleme → öneri → bildirimler → profil soruları → maç sonrası: oynanan kadro, özellik puanı, maçın oyuncusu → arkadaşlar, engelle ve bildir → kadro kartı ve askıya alma → müsaitlik ve havuz → forma → skor, gol ve asist → sohbet → sağlık kontrolü → … → kalıcı takım) ve hata durumlarını sırayla dener:

| # | İstek | Beklenen |
|---|---|---|
| 1 | Register | 201 `{ userId, accessToken, expiresIn }` (her çalıştırmada yeni e-posta; otomatik giriş) |
| 2 | Register, aynı e-posta | 409 `auth.email_taken` |
| 2a | Register, 18 yaş onayı yok | 400 `validation.failed`, `errors.isAdult` (Dilim 25, Karar 30-4: kayıt gövdesinde `isAdult: true` şart) |
| 3 | Login | 200 `{ userId, accessToken, expiresIn }`; token `accessToken` değişkenine yazılır. Refresh token gövdede değil çerezde (`__Secure-halisaha_refresh`: HttpOnly, Secure, SameSite=Strict, Path=/api/auth); değeri `refreshCookie` değişkenine yazılır |
| 4 | Login, yanlış parola | 401 `auth.invalid_credentials`, `WWW-Authenticate: Bearer` |
| 5 | Me | 200, kendi bilgilerin ve profilin; `rating` ve `reliability` null (yeni oyuncu, eşiklerin altında) |
| 6 | Me, token yok | 401 `auth.unauthenticated`, `WWW-Authenticate: Bearer` |
| 7 | Me, geçersiz token | 401 `auth.unauthenticated`, `WWW-Authenticate: Bearer error="invalid_token"` |
| 8 | Admin login | 200; token `adminToken` değişkenine yazılır |
| 9 | Me, admin | 200, `isAdmin: true`, `profile: null` (admin oyuncu değil) |
| 10 | Saha ekle (admin) | 201 `{ id }` + `Location`; Id `venueId` değişkenine yazılır |
| 11 | Saha ekle (oyuncu) | 403 `auth.forbidden` |
| 12 | Sahalar, ilçeye göre (oyuncu) | 200, yeni saha listede |
| 13 | Saha pasife al (admin) | 204 |
| 14 | Saha detayı (oyuncu) | 200, `isActive: false` (pasif saha detayda görünür, listede görünmez) |
| 15 | Olmayan saha | 404 `venue.not_found` |
| 16 | Maç için saha ekle (admin) | 201; Id `matchVenueId` değişkenine yazılır (13. istek ilk sahayı pasife aldı) |
| 17 | Maç aç (oyuncu) | 201 `{ id }` + `Location`; başlangıç iki gün sonra 20:00 `+03:00`; Id `matchId` değişkenine yazılır |
| 18 | Maç aç, pasif saha | 409 `match.venue_inactive` |
| 19 | Maç aç (admin) | 403 `match.player_profile_required` (admin'in oyuncu profili yok) |
| 20 | Maç aç, 31 gün sonra | 400 `match.start_too_far` |
| 21 | Maç detayı (oyuncu) | 200, `state: Open`, `missingPlayers: 11`, organizatör "Ad S." biçiminde, `startsAt` `…T17:00:00+00:00` (UTC) |
| 22 | Olmayan maç | 404 `match.not_found` |
| 23 | Maç ara, konumla | 200, yeni maç `distanceKm` ile listede |
| 24 | Maç ara, bölge vermeden | 200, profil ilçesinde arar; yeni maç listede, `distanceKm: null` |
| 25 | Maç ara, yarım konum | 400 `validation.failed`, `errors.longitude` |
| 26 | Maç ara (admin, bölge yok) | 400 `match.search_area_required` (geriye düşülecek profil ilçesi yok) |
| 27 | İkinci oyuncu kaydı (Mert) | 201; token `mertToken`, Id `mertId`, refresh çerezi `mertRefreshCookie` değişkenine yazılır (kayıt da oturum başlatır) |
| 28 | Mert başvurur | 201 `{ id }`; Id `applicationId` değişkenine yazılır |
| 29 | Mert tekrar başvurur | 409 `request.pending_exists` |
| 30 | Mert başvuru listesine bakar | 403 `match.not_organizer` (liste yalnızca organizatörün) |
| 31 | Organizatör başvuruları görür | 200, Mert "Mert K." + pozisyon; `rating` ve `reliability` null; tam soyadı cevapta yok |
| 32 | Mert kendini kabul etmeye çalışır | 403 `request.not_responder` |
| 33 | Organizatör kabul eder | 204, Mert kadroya girer |
| 34 | Kadro (Mert bakar) | 200, organizatör başta, herkes "Ad S." |
| 35 | Organizatör maçtan ayrılmaya çalışır | 409 `match.organizer_cannot_withdraw` (iptal etmeli) |
| 36 | Mert maçtan ayrılır | 204 |
| 37 | Kapasite, eksik alan | 400 `validation.failed`, `errors.externalPlayerCount` |
| 38 | Kapasite 10, dışarıdan 0 | 204 |
| 39 | Mert maçı iptal etmeye çalışır | 403 `match.not_organizer` |
| 40 | Organizatör iptal eder | 204 |
| 41 | Tekrar iptal | 409 `match.not_open` (iptal bir olay, iki kez olmaz) |
| 42 | İkinci maç aç | 201; Id `playedMatchId` değişkenine yazılır (ilk maç iptal edildi) |
| 43 | Mert başvurur | 201; Id `playedApplicationId` değişkenine yazılır |
| 44 | Organizatör kabul eder | 204 |
| 45 | Mert maçı tamamlamaya çalışır | 403 `match.not_organizer` |
| 46 | Tamamla, maç başlamadan | 409 `match.not_started` |
| 47 | Yoklama, `NotRecorded` | 400 `validation.failed` (şekil hatası veritabanına gitmeden) |
| 48 | Yoklama, maç tamamlanmadan | 409 `attendance.match_not_completed` |
| 49 | Yoklama (organizatör) | 200, iki oyuncu, organizatör başta, hepsi `NotRecorded`, `editableUntil: null` |
| 50 | Yoklama (Mert) | 200, yalnızca kendi satırı (G3) |
| 51 | Puan, maç tamamlanmadan | 409 `rating.match_not_completed` |
| 52 | Puan sayfası (Mert) | 200, `canRate: false`, `ratableUntil: null`, liste boş |
| 53 | Puan sayfası (admin, kadroda değil) | 403 `rating.not_participant` |
| 54 | İkinci maçı iptal et | 204 |
| 55 | Mert'in oyuncu kodu (Me) | 200, `profile.playerCode` `HS-XXXX-XXXX` biçiminde; `mertCode` değişkenine yazılır |
| 56 | Kodla oyuncu bul | 200 `{ playerId, displayName, position }`, "Mert K."; tam soyadı cevapta yok |
| 57 | Kodla oyuncu bul, bozuk kod | 400 `player.invalid_code` |
| 58 | Kodla oyuncu bul, olmayan kod | 404 `player.not_found` |
| 59 | Birlikte oynadıklarım | 200, boş liste (canlı API'de tamamlanmış maç yok) |
| 60 | Üçüncü maç aç | 201; Id `inviteMatchId` değişkenine yazılır |
| 61 | Mert'i id ile davet et | 403 `invitation.not_teammate` (birlikte oynamadılar; id ile yalnızca birlikte oynadıkların) |
| 62 | Mert'i kodla davet et | 201 `{ id }`; Id `invitationId` değişkenine yazılır |
| 63 | Tekrar davet | 409 `request.pending_exists` |
| 64 | Davet, id ve kod birlikte | 400 `validation.failed` (ikisinden tam biri) |
| 65 | Organizatörün istek listesi | 200, davet `type: Invitation` ile listede |
| 66 | Mert'in gelen davetleri | 200, davet; organizatör "Ahmet Y.", `state: Open`, `missingPlayers: 13` |
| 67 | Mert daveti kabul eder | 204, Mert kadroya girer |
| 68 | Mert'in gelen davetleri | 200, boş |
| 69 | Maçlarım, yaklaşan (Mert) | 200 `{ items, page, pageSize, hasMore }`, üçüncü maç `kind: Player`, `myAttendance: null` |
| 70 | Maçlarım, geçmiş (Mert) | 200, iptal edilen ikinci maç (54), `Cancelled`, kendi yoklaması `NotRecorded`; ayrıldığı ilk maç yok |
| 71 | Maçlarım, yaklaşan (organizatör) | 200, üçüncü maç `kind: Organizer`, `missingPlayers: 12` |
| 72 | Maçlarım, bilinmeyen sekme | 400 `validation.failed`, `errors.when` |
| 73 | Mert maç açar | 201; Id `mertMatchId` değişkenine yazılır |
| 74 | Ahmet Mert'in maçına başvurur | 201; Id `myApplicationId` değişkenine yazılır |
| 75 | Başvurularım (Ahmet) | 200 `[{ applicationId, match, appliedAt }]`, organizatör "Mert K." |
| 76 | Mert maçını iptal eder | 204 |
| 77 | Başvurularım | 200, başvuru duruyor, maç `Cancelled` (Karar 9: kapandığını görürsün) |
| 78 | Ahmet başvurusunu geri çeker | 409 `match.not_open` (iptal edilen maçta geri çekilecek bir şey kalmadı) |
| 79 | Üçüncü maçı iptal et | 204 |
| 80 | Oturumu yenile (Ahmet) | 200, login ile aynı gövde, `expiresIn: 900` (15 dk); yeni çerez `refreshCookie`'ye, eskisi `oldRefreshCookie`'ye yazılır |
| 81 | Yeni access token'la Me | 200, aynı kullanıcı |
| 82 | Çerezsiz yenileme | 401 `auth.refresh_invalid` |
| 83 | Eski çerezle yenileme | 401 `auth.refresh_invalid` + çerezi silen `Set-Cookie`: tüketilmiş token tekrar geldi (tekrar kullanım), oturum iptal edilir; API log'una uyarı düşer |
| 84 | En yeni çerezle yenileme | 401: 83 bütün oturumu iptal etti, Ahmet'in yeni çerezi de geçersiz |
| 85 | Mert çıkış yapar | 204 + çerezi silen `Set-Cookie` |
| 86 | Mert'in çereziyle yenileme | 401: çıkış oturumu bitirdi |
| 87 | Çerezsiz çıkış | 204 (çıkış hiç hata vermez) |
| 88 | İller (anonim) | 200, 81 il Türkçe alfabe sırasıyla (Bursa, Çanakkale, Denizli; Iğdır, Isparta, İstanbul, İzmir), `Cache-Control: public, max-age=86400`; Burdur'un Id'si `provinceId` değişkenine yazılır |
| 89 | Burdur'un ilçeleri (anonim) | 200, profil ilçesi (`districtId`) listede |
| 90 | Olmayan il | 404 `location.province_not_found` |
| 91 | Web uygulaması (`/`) | 200 `text/html`, Blazor uygulamasının sayfası (anonim) |
| 92 | Uygulama sayfası (`/me/matches`) | 200, aynı sayfa: sayfalar arası yönlendirmeyi tarayıcıdaki uygulama yapar |
| 93 | Bilinmeyen API adresi | 401 `auth.unauthenticated`, JSON; uygulama sayfası dönmez (`/api/...` için ayrı fallback) |
| 94 | Ekranlar için maç aç (Ahmet) | 201; Id `screenMatchId` değişkenine yazılır |
| 95 | Detay (Ahmet, organizatör) | 200, `viewer: { relation: Organizer, requestId: null, actions: [] }` (yönetim ekranı Dilim 14) |
| 96 | Detay (Mert) | `viewer.relation: None`, `actions: [Apply]` |
| 97 | Mert başvurur | 201; Id `screenApplicationId` değişkenine yazılır |
| 98 | Detay (Mert) | `relation: Applicant`, `requestId` = başvurunun Id'si, `actions: [Withdraw]` |
| 99 | Maç ara (Mert, konumla) | Kartta `myStatus: Applicant` (karar 2B) |
| 100 | Maç ara (Ahmet, konumla) | Kendi maçı listede, `myStatus: Organizer` |
| 101 | Ahmet Mert'i kabul eder | 204 |
| 102 | Detay (Mert) | `relation: Participant`, `actions: [Leave]` |
| 103 | Kadro (Mert) | `isMe` yalnızca "Mert K." satırında `true` |
| 104 | Detay (admin, profili yok) | `relation: None`, `actions: []` |
| 105 | Maçı iptal et (Ahmet) | 204 |
| 106 | Detay (Mert) | `state: Cancelled`; Mert kadroda (`Participant`) ama düğme yok |
| 107 | Ahmet telefonunu kadroda gösterir | 204 |
| 108 | Mert telefonunu kadroda gösterir | 204 |
| 109 | Numarasız göster | 400 `validation.failed` (showOnRoster) |
| 110 | Me (Mert) | numara kırpılmış, showPhoneOnRoster true |
| 111 | Yönetilecek maç aç (Ahmet) | 201 |
| 112 | Mert başvurur | 201 |
| 113 | Maçlarım (Ahmet) | pendingApplications 1 |
| 114 | Maçlarım (Mert) | oyuncu satırı yok, sayı da yok |
| 115 | Kadro (Mert, başvuran) | kimsenin numarası yok |
| 116 | Ahmet Mert'i kabul eder | 204 |
| 117 | Kadro (Mert) | Ahmet'in numarası ve kendi numarası |
| 118 | Kadro (admin, kadroda değil) | numara yok |
| 119 | Kapasiteyi değiştir (Ahmet) | 204 |
| 120 | Maçı iptal et (Ahmet) | 204 |
| 121 | Kadro (Mert) | iptal edilmiş maçta numara yok |
| 122 | Ahmet numarasını siler | 204 |
| 123 | Maç aç, +1'lerle (Ahmet) | 201 |
| 124 | Maç aç, sayı listeyle çelişir | 400 `validation.failed` |
| 125 | Kadro (Ahmet) | +1'ler kısaltılmış adla, kural düzeni |
| 126 | Kadro düzenle, +1'lerin yeri (Ahmet) | 204 |
| 127 | Kadro | elle düzen, Eren defansta, adsız +1 B'nin kalesinde |
| 128 | Kadro düzenle, olmayan +1 | 409 `lineup.roster_changed` |
| 129 | +1 adı geçersiz (Ayarlar) | 400 `guest.invalid_name` |
| 130 | Ayarlar: Eren'in adı tam yazılır, adsız +1 çıkar | 204 |
| 131 | Kadro | tek +1, yeri korunur |
| 132 | Otomatiğe dön | 204 |
| 133 | Takımları dengele, +1 seviyesi 9 (Dilim 18) | 400 `validation.failed` |
| 134 | Takımları dengele, kadroda yalnızca Ahmet | 409 `lineup.balance_too_few` |
| 135 | Maçı iptal et (Ahmet) | 204 |
| 136 | Üçüncü oyuncu kaydı (Selin) | 201 |
| 137 | Profil, boş ad | 400 `validation.failed` |
| 138 | Profil güncelle (Selin) | 204 |
| 139 | Me (Selin) | yeni ad, mevki ve taraf; seviye geçici (3), profilden değişmez (Dilim 22) |
| 140 | Profil (admin, oyuncu profili yok) | 403 `profile.required` |
| 141 | Parola, mevcut yanlış | 400 `auth.wrong_password` |
| 142 | Parola, yenisi eskisiyle aynı | 400 `validation.failed` |
| 143 | Parola değiştir (Selin, bu oturum kalır) | 204 |
| 144 | Oturumu yenile (Selin) | 200, parolayı değiştiren oturum düşmedi |
| 145 | Login, yeni parola (Selin) | 200 |
| 146 | Silme önizlemesi (Selin) | 200, etkilenen bir şey yok |
| 147 | Hesabı sil, yanlış parola | 400 `auth.wrong_password` |
| 148 | Hesabı sil (admin, oyuncu profili yok) | 403 `profile.required` |
| 149 | Hesabı sil (Selin) | 204 |
| 150 | Oturumu yenile (silinmiş) | 401, bütün oturumlar bitti |
| 151 | Login (silinmiş hesap) | 401 `auth.invalid_credentials` |
| 152 | İlanı çöz, boş metin | 400 `validation.failed` (Dilim 19) |
| 153 | İlanı çöz (Ahmet) | 200 altı alanlı öneri; anahtar yoksa 503 `ai.unavailable` (ikisi de doğru); hiçbir şey yazmaz |
| 154 | İlanı çöz (admin, oyuncu profili yok) | 403 `match.player_profile_required` |
| 155 | Sana uygun maçlar (Mert) | 200, en fazla 5; her biri `{ match, reasons }`, en fazla 2 gerekçe, puan yok (Dilim 20) |
| 156 | Sana uygun maçlar (admin, oyuncu profili yok) | 200 boş |
| 157 | Sana uygun maçlar (giriş yok) | 401 |
| 158 | Davet önerisi (Mert, organizatör değil) | 403 `match.not_organizer` |
| 159 | Davet önerisi (olmayan maç) | 404 `match.not_found` |
| 160 | Bildirimlerim (Ahmet) | 200, en yeni üstte; Mert'in başvurusu `ApplicationReceived`, aktör "Mert K." (Dilim 21). `actorId` yalnızca arkadaşlık bildirimlerinde dolu, maç bildirimlerinde null (Dilim 26) |
| 161 | Okunmamış sayısı (Ahmet) | 200 `{ count, friendRequests, messages }`, `count` en az 1; `friendRequests` 0 (Dilim 26: Arkadaşlar sekmesinin rozeti) |
| 162 | Okundu, `upTo` tarih değil | 400 `validation.failed` |
| 163 | Okundu işaretle (Ahmet, listedeki en yeniye kadar) | 204 |
| 164 | Okunmamış sayısı (Ahmet) | 0 |
| 165 | Bildirimlerim (Mert) | 200, Ahmet'in bildirimi yok; aktör hiç Mert değil (kendi işi bildirilmez) |
| 166 | Bildirimlerim (giriş yok) | 401 |
| 167 | Profil soruları (Mert) | 200, bekliyor; seviye geçici (3), hesap yok (Dilim 22) |
| 168 | Profil soruları, kaleci ama kalecilik cevabı yok | 400 `assessment.missing_answer` |
| 169 | Profil sorularını cevapla (Mert, forvet) | 200, hesabın dökümü: 4,2 → 4 |
| 170 | Me (Mert) | seviye 4, beş özellik, bekliyor değil |
| 171 | Profil soruları (admin, oyuncu profili yok) | 403 `profile.required` |
| 172 | Profil soruları (giriş yok) | 401 |
| 173 | Maç sonrası için maç aç (Ahmet) | 201; Id `postMatchId` değişkenine yazılır (Dilim 22) |
| 174 | Mert başvurur | 201; Id `postApplicationId` |
| 175 | Ahmet Mert'i kabul eder | 204 |
| 176 | Böyle mi oynadınız?, maç tamamlanmadan | 409 `lineup.played_match_not_completed` (gövdesiz `PUT …/played-lineup` = "böyle oynadık") |
| 177 | Böyle mi oynadınız? (Mert, organizatör değil) | 403 `match.not_organizer` |
| 178 | Oynanan kadro düzeltmesi, takım yok | 400 `validation.failed` (gövde `PUT …/lineup` ile aynı) |
| 179 | Puan, özelliğin değeri yok | 400 `validation.failed` (`attributes: [{ attribute, value, changed }]`) |
| 180 | Maçın oyuncusu, kendine oy | 400 `mvp.self_vote` |
| 181 | Maçın oyuncusu, aday yok | 400 `validation.failed` (`playerId` ya da `guestId`, tam biri) |
| 182 | Maçın oyuncusu, maç tamamlanmadan | 409 `mvp.match_not_completed` |
| 183 | Maçın oyuncusu (giriş yok) | 401 |
| 184 | Puan sayfası (Mert) | 200, `mvp` bloğu: oy yok, aday yok (maç tamamlanmadı) |
| 185 | Maç detayı (Mert) | 200, `mvp: null` (açıklanmadı) |
| 186 | Profil: kadroda maç · MVP göster (Mert) | 204 (`showMatchRecord: true`) |
| 187 | Me (Mert) | 200, `profile.matchRecord: { showOnRoster: true, matches: 0, mvps: 0 }` |
| 188 | Kadro (Ahmet) | 200, `record` yalnızca Mert'in satırında; `playedLineup: null` (maç açık) |
| 188a | Takımları dengele (Ahmet) | 200; genetik algoritma (Dilim 25): iki takımın dizilişi ve herkesin yeri, `balance: { total, criteria }` (beş ölçüt, ağırlık 5–1). Taslak gövdesi `balanceDraft` değişkenine |
| 188b | Taslağın dengesi, öneri aynen | 200, `total` 188a'nınkiyle aynı (`POST …/lineup/balance-score`, hiçbir şey yazmaz) |
| 188c | Taslağın dengesi, aynı yere iki kişi | 400 `lineup.slot_taken` (`PUT …/lineup` ile aynı kurallar) |
| 188d | Taslağın dengesi (Mert, organizatör değil) | 403 `match.not_organizer` |
| 189 | Maçı iptal et (Ahmet) | 204 |
| 190 | Parolamı unuttum, e-posta değil | 400 `validation.failed` (Dilim 23a) |
| 191 | Parolamı unuttum (Mert'in adresi) | 202, gövdesiz; mail arka planda (Development'ta Mailpit: http://localhost:8025) |
| 192 | Parolamı unuttum (kayıtsız adres) | 202, gövdesiz: 191 ile birebir aynı (hesap var mı söylemez), mail yok |
| 193 | Yeni parola, geçersiz bağlantı | 400 `auth.invalid_reset_token` (süresi dolmuş, kullanılmış, bozuk: hangisi olduğu söylenmez) |
| 194 | Yeni parola, token yok | 400 `validation.failed` |
| 195 | Ahmet'in oyuncu kodu (Me) | 200; kod `ahmetCode` değişkenine yazılır (Dilim 26) |
| 196 | Arkadaş isteği, kendi kodu | 400 `friend.self` |
| 197 | Arkadaş isteği, bozuk kod | 400 `player.invalid_code` |
| 198 | Ahmet Mert'e istek atar (kodla) | 201 `{ requestId, playerId, displayName: "Mert K.", becameFriends: false }` |
| 199 | Tekrar istek | 409 `friend.request_pending` |
| 200 | İsteklerim (Ahmet) | 200, `outgoing` tek istek `Pending`, `incoming` boş |
| 201 | İsteklerim (Mert) | 200, `incoming` Ahmet'ten tek istek |
| 202 | Okunmamış sayısı (Mert) | 200, `friendRequests: 1` (Arkadaşlar sekmesinin rozeti) |
| 203 | Ahmet isteğini geri çeker | 204 |
| 204 | Mert geri çekilen isteği kabul etmeye çalışır | 404 `friend.request_not_found` |
| 205 | Mert Ahmet'e istek atar | 201 |
| 206 | Ahmet kabul eder | 204; Mert'e `FriendRequestAccepted` bildirimi |
| 207 | Arkadaşlarım (Ahmet) | 200, yalnızca Mert ("Mert K.") |
| 208 | Arkadaş profili (Ahmet → Mert) | 200, `hidden: false`, pozisyon dolu, `level: null` (3 puandan önce); e-posta ve telefon yok |
| 209 | Arkadaş profili, arkadaş değil | 404 `friend.not_found` (kim olduğu sızmaz) |
| 210 | Arkadaşlık bağlantısı oluştur (Ahmet) | 201 `{ token, expiresAt, joinedCount: 0 }`; 7 gün geçerli, eskisi çalışmaz |
| 211 | Bağlantı önizleme (anonim) | 200, yalnızca `{ ownerName, expiresAt }`: sahibinin Id'si çıkmaz |
| 212 | Bağlantıyı kabul (Mert, zaten arkadaş) | 200, `alreadyFriends: true` |
| 213 | Bağlantıyı kapat (Ahmet) | 204 |
| 214 | Kapatılan bağlantı | 404 `friend.link_invalid` |
| 215 | Mert'i engelle (Ahmet) | 204 |
| 216 | Arkadaşlarım (Ahmet) | 200, boş: engel arkadaşlığı bitirir |
| 217 | Engellediklerim (Ahmet) | 200, Mert listede |
| 218 | Mert Ahmet'e istek atar | 409 `friend.request_unavailable`: engellendiği söylenmez (B3) |
| 219 | Bildir, not 281 karakter | 400 `report.note_too_long` |
| 220 | Bildir (Ahmet → Mert) | 204 (bildirim aynı zamanda engeldir; Mert öğrenmez) |
| 221 | Tekrar bildir | 409 `report.already_open` |
| 222 | Bildirimler (Mert, admin değil) | 403 |
| 223 | Açık bildirimler (admin) | 200, Mert hakkındaki bildirim `Harassment`, notuyla, `reviewedAt: null` |
| 224 | İncelendi (admin) | 204 |
| 225 | Açık bildirimler (admin) | 200, incelenen listede yok |
| 226 | Engeli kaldır (Ahmet) | 204 (arkadaşlık geri gelmez) |
| 227 | Arkadaşlarım (giriş yok) | 401 |
| 228 | Kadro kartı için maç aç (Ahmet) | 201; Id `cardMatchId` değişkenine yazılır (Dilim 26 Parti 2) |
| 229 | Mert başvurur | 201; Id `cardApplicationId` |
| 230 | Ahmet kabul eder | 204 |
| 231 | Kadro (Ahmet) | 200; kendi satırında `participationId: null`, Mert'in satırında katılım (kişinin Id'si yok), `friendId: null`, `friendRequestSent: false`; katılım `cardParticipationId` değişkenine yazılır |
| 232 | Kadro kartı: arkadaş isteği (Ahmet → Mert) | 201 `{ displayName: "Mert K.", becameFriends: false }` (Id dönmez) |
| 233 | Kadro kartı: tekrar istek | 409 `friend.request_pending` |
| 234 | Kadro kartı: başka katılım | 404 `participant.not_found` |
| 235 | Kadro kartı: bildir (Ahmet → Mert) | 204 (bildir = engel; bekleyen istek kapanır) |
| 236 | Askı önizlemesi (Mert, admin değil) | 403 |
| 237 | Askı önizlemesi (admin) | 200 `{ fullName: "Mert Kaya", openReports ≥ 1, matchesToCancel, matchesToLeave ≥ 1 }` |
| 238 | Askıya al, iç not yok | 400 `suspension.note_required` |
| 239 | Askıya al (admin) | 200 `{ cancelledMatches, leftMatches ≥ 1, reviewedReports ≥ 1 }`; Mert'e mail (Mailpit) |
| 240 | Tekrar askıya al | 409 `suspension.already_active` |
| 241 | Mert giriş, doğru parola | 403 `account.suspended` + `supportEmail` (yanlış parolada her zamanki 401) |
| 242 | Mert'in çerezi | 401 `auth.refresh_invalid` (askı bütün oturumları kapatır) |
| 243 | Ahmet kodla Mert'e istek | 404 `player.not_found` (askıdaki aramada yok) |
| 244 | Askıdakiler (admin) | 200, Mert iç notuyla listede |
| 245 | Askıyı kaldır (admin) | 204; Mert'e "hesabın yeniden açık" maili |
| 246 | Tekrar kaldır | 409 `suspension.not_active` |
| 247 | Mert giriş | 200; token `mertToken` |
| 248 | Kadro kartının maçı (Ahmet) | 200, kadroda yalnızca Ahmet (askıyla Mert maçtan çıktı, kaldırınca geri girmez) |
| 249 | Kadro kartının maçını iptal et (Ahmet) | 204 |
| 250 | Müsaitliğim, yok (Mert) | 204 (Dilim 27) |
| 251 | Müsait ol, gün yok | 400 `validation.failed`, `errors.days` |
| 252 | Müsait ol, dört ilçe | 400 `validation.failed`, `errors.districtIds`; gün `poolDay` değişkenine yazılır (5 gün sonra, Türkiye tarihi) |
| 253 | Müsait ol (admin) | 409 `availability.profile_required` |
| 254 | Müsait ol (Mert, 5 gün sonra akşam, fark etmez, ilçe) | 204 |
| 255 | Müsaitliğim (Mert) | 200, gün, dilim, pozisyon, ilçe adıyla, `repeats: false` |
| 256 | Uzat, tek seferlik | 409 `availability.not_repeating` |
| 257 | Havuz için maç aç (Ahmet, 5 gün sonra 19:00) | 201; Id `poolMatchId` değişkenine yazılır |
| 258 | Havuz (Ahmet), Mert engelli | 200, Mert yok (235'te bildirirken engellendi; engel iki yönde havuzdan çıkarır) |
| 259 | Engeli kaldır (Ahmet → Mert) | 204 |
| 260 | Havuz (Mert, organizatör değil) | 403 `match.not_organizer` |
| 261 | Havuz (Ahmet) | 200, Mert "Mert K.", `positions: ["Any"]`, `recommended` (temiz veritabanında `true`; ilin açık maçlarına bağlı); alanlar yalnızca `playerId, displayName, positions, recommended, reasons` (gün, ilçe, görünürlük yok) |
| 262 | Davet, kaynak yok (Ahmet → Mert) | 403 `invitation.not_teammate` (tanımadığı birini Id ile yalnızca havuzdan davet eder) |
| 263 | Havuzdan davet (`source: "Pool"`) | 201; Id `poolInvitationId` değişkenine yazılır |
| 264 | Havuz (Ahmet) | 200, Mert yok (bekleyen davet) |
| 265 | İkinci havuz maçı (Ahmet, aynı akşam 20:00) | 201; Id `poolMatch2Id` |
| 266 | Havuzdan ikinci davet | 409 `invitation.pool_limit` (aynı organizatör, 24 saat) |
| 267 | Mert daveti reddeder | 204 |
| 268 | Havuz, ikinci maç (Ahmet) | 200, Mert yok (havuz davetini reddeden o organizatörün havuzunda 7 gün görünmez) |
| 269 | Havuzdan davet, ret penceresinde | 404 `player.not_found` (neden görünmediği söylenmez) |
| 270 | Müsait değilim (Mert) | 204 |
| 271 | Müsaitliğim (Mert) | 204 |
| 272 | Müsaitlik (giriş yok) | 401 `auth.unauthenticated` |
| 273 | Havuz maçını iptal et (Ahmet) | 204 |
| 274 | İkinci havuz maçını iptal et (Ahmet) | 204 |
| 275 | Formanı seç (Ahmet) | 204 (Dilim 29: hazır avatar, renk ve 1–99 numara) |
| 276 | Profilde forma (Ahmet) | 200, `profile.jersey: { color, number }` |
| 277 | Forma, numara yok | 400 `profile.jersey_incomplete` |
| 278 | Forma, 100 numara | 400 `profile.invalid_jersey_number` |
| 279 | Forma (admin) | 403 `profile.required` |
| 280 | Forma (giriş yok) | 401 `auth.unauthenticated` |
| 281 | Formayı kaldır (Ahmet) | 204, yeniden baş harfler |
| 282 | Maç sonucu, bitmemiş maç (Ahmet) | 200, skor ve golcü yok (Dilim 30; tamamlanmış maçın başarılı yolu Api testlerinde: zaman ister) |
| 283 | Skor gir, maç tamamlanmadı (Ahmet) | 409 `stats.match_not_completed` |
| 284 | Skor gir, tek taraf (Ahmet) | 400 `stats.score_incomplete` |
| 285 | Skor gir (Mert, organizatör değil) | 403 `match.not_organizer` |
| 286 | Golünü yaz, maç tamamlanmadı (Ahmet) | 409 `stats.match_not_completed` |
| 287 | Golünü yaz, eksi değer (Ahmet) | 400 `stats.invalid_value` |
| 288 | Onay, boş liste (Ahmet) | 400 `stats.nothing_to_approve` |
| 289 | İstatistiklerim (Ahmet) | 200, toplamlar ve maç geçmişi |
| 290 | İstatistiklerim (admin) | 403 `profile.required` |
| 291 | Arkadaş sıralaması (Ahmet) | 200, ben de listedeyim |
| 292 | Maç sonucu (giriş yok) | 401 `auth.unauthenticated` |
| 293 | Sohbet için maç aç (Ahmet, 6 gün sonra 19:00) | 201 |
| 294 | Kadroya yaz (Ahmet) | 201 |
| 295 | Boş mesaj (Ahmet) | 400 `chat.empty` |
| 296 | Kadroda olmayan yazamaz (Mert) | 403 `chat.not_on_roster` |
| 297 | Kadroda olmayan okuyamaz (Mert) | 403 `chat.not_on_roster` |
| 298 | Mert başvurur (sohbet maçı) | 201 |
| 299 | Ahmet kabul eder (sohbet maçı) | 204 |
| 300 | Mert yazar | 201 |
| 301 | Kadro sohbeti (Ahmet) | 200, eskiden yeniye; gönderenin Id'si yok |
| 302 | Okunmamış sayısı (Ahmet) | 200, `messages: 1` |
| 303 | Okudum (Ahmet) | 204 |
| 304 | Sohbetlerim (Ahmet) | 200, okunmamış 0 |
| 305 | Kendine mesaj: arkadaşın değil (Ahmet) | 404 `friend.not_found` |
| 306 | Olmayan mesajı bildir (Ahmet) | 404 `chat.message_not_found` |
| 307 | Kadro sohbeti (giriş yok) | 401 `auth.unauthenticated` |
| 308 | Uygulaması mesajları aldı: iki gri tik (Mert) | 204 |
| 309 | Okudum (Mert) | 204 |
| 310 | Başkasının mesajını silemez (Ahmet) | 404 `chat.message_not_found` |
| 311 | Kendi mesajını siler (Mert) | 204 |
| 312 | Kadro sohbeti: görülen ve silinen (Ahmet) | 200, `isDelivered`, `seenBy: 1`; silinende `isDeleted`, metin boş |
| 313 | Mesaj sil (giriş yok) | 401 `auth.unauthenticated` |
| 314 | Sohbet maçını iptal et (Ahmet) | 204 |
| 315 | Sağlık kontrolü (anonim) | 200 `Healthy` (düz metin; veritabanı kapalı ya da il listesi boşsa 503 `Unhealthy`) |
| 319 | Haftalık maç aç (Ahmet, 6 gün sonra 21:00) | 201 `{ id }` (Dilim 35) |
| 320 | Maç detayı | 200, `weekly` `{ repeats: true, nextOpened: false, heldSpots: 0, askedMe: false }` |
| 321 | Tekrarı kapat, alan yok | 400 `validation.failed` |
| 322 | Tekrarı kapat (Mert, organizatör değil) | 403 `match.not_organizer` |
| 323 | Tekrarı kapat (Ahmet) | 204 |
| 324 | Başvuru, `source=Weekly` | 400 `request.source_reserved` |
| 325 | Haftalık maçı iptal et (Ahmet) | 204 |
| 326 | Özet (admin) | 200, toplamlar ve sekiz hafta; ad, e-posta, telefon yok (Dilim 36a) |
| 327 | Özet (Mert, admin değil) | 403 `auth.forbidden` |
| 328 | Açık şikâyet sayısı (admin) | 200 `{ count }` |
| 329 | Sahalar, `status=Closed` (admin) | 200, 13'te kapatılan saha da; `total`, `activeCount`, `closedCount` |
| 330 | Saha (admin) | 200, `upcomingMatches`, `weeklySeries`, `totalMatches` ile |
| 331 | Saha ekle, enlem ve boylam ters | 400 `venue.outside_turkey` |
| 332 | Üyeler, ad aramasıyla (admin) | 200; e-posta ve telefon yok (Dilim 36b) |
| 333 | Üyeler (Mert, admin değil) | 403 `auth.forbidden` |
| 334 | Üye (admin) | 200, şikâyetler ve askı geçmişi |
| 335 | Maçlar, `when=Cancelled` (admin) | 200, `upcomingCount`, `pastCount`, `cancelledCount`; telefon yok |
| 336 | Maç (admin) | 200, kadro tam adla |
| 337 | Saha öner (Mert) | 201; Id `suggestionId` (Dilim 36c) |
| 338 | Saha öner, aynısı yeniden | 409 `venue_suggestion.already_suggested` |
| 339 | Öneriler (Mert, admin değil) | 403 `auth.forbidden` |
| 340 | Öneriyi kapat, neden `Approved` | 400 `venue_suggestion.invalid_reason` |
| 341 | Öneriden saha ekle (admin) | 201; telefon ve özelliklerle, Id `suggestedVenueId` |
| 342 | Saha (Mert) | 200, `phone` tek biçimde, `features` |
| 343 | Önerilerim (Mert) | 200, `Approved` |
| 344 | Öneriyi kapat, karar verilmiş | 409 `venue_suggestion.already_decided` |
| 345 | Sahanın telefonu Türkiye numarası değil | 400 `venue.invalid_phone` |
| 346 | İşlem kaydı, `group=Venues` (admin) | 200, en üstte `SuggestionApproved` |
| 347 | Önerilen sahayı pasife al (admin) | 204 (sonraki koşu aynı listeyle başlasın) |
| 348 | Google düğmesi açık mı (girişsiz) | 200 |
| 349 | Google'dan dönmeden kayıt | 404 auth.google_expired |
| 350 | Maç aç (Ahmet) | 201 |
| 351 | Paylaşılan maç, girişsiz | 200, kişi bilgisi yok |
| 352 | Maçın kendisi, girişsiz | 401 |
| 353 | Maçı düzenle (Mert, organizatör değil) | 403 match.not_organizer |
| 354 | Maçı düzenle, saat yok (Ahmet) | 400 validation.failed |
| 355 | Maçı düzenle: ücret (Ahmet) | 204 |
| 356 | Paylaşılan maçta yeni ücret | 250 |
| 357 | Pozisyon seç, bilinmeyen | 400 |
| 358 | Maçı iptal et (Ahmet) | 204 |
| 359 | Takım kur, iki harfli ad (Ahmet) | 400 squad.invalid_name |
| 360 | Takım kur (Ahmet) | 201 |
| 361 | Takım, üye değil (Mert) | 404 squad.not_found |
| 362 | Takım bağlantısı aç (Ahmet) | 201 |
| 363 | Bağlantının takımı, girişsiz | 200 |
| 364 | Bağlantıyla katıl (Mert) | 200 |
| 365 | Takım sayfası (Mert, üye): oyuncu Id'leri yok | 200 |
| 366 | Bağlantı aç (Mert, yönetici değil) | 403 squad.not_manager |
| 367 | Takım maçı aç (Ahmet) | 201 |
| 368 | Takım maçı aç, aynı saatte (Ahmet) | 409 squad.match_too_close |
| 369 | Ana sayfa (Mert): "var mısın?" bekliyor | 200 |
| 370 | Varım (Mert) | 204 |
| 371 | Kadro seçme ekranı (Mert, yönetici değil) | 403 squad.not_manager |
| 372 | Kadro seçme ekranı (Ahmet) | 200 |
| 373 | Kadroyu açıkla, boş yerler ilanda (Ahmet) | 204 |
| 374 | Maç (Mert): kadroda, takım bölümüyle | 200 |
| 375 | Takımı kapat, yaklaşan maç var (Ahmet) | 409 squad.has_upcoming_match |
| 376 | Takım adını bildir (Mert) | 204 |
| 377 | Bildirilen takımlar (Mert, admin değil) | 403 auth.forbidden |
| 378 | Bildirilen takımlar (admin) | 200 |
| 379 | Takım adını sıfırla (admin) | 204 |
| 380 | Takımlarım (Ahmet): ad sıfırlandı | 200 |
| 381 | Mert'i takımdan çıkar (Ahmet) | 204 |
| 382 | Kadro: Mert maçtan da çıktı | 200 |
| 383 | Takım maçını iptal et (Ahmet) | 204 |
| 384 | Takımı kapat (Ahmet) | 204 |
| 385 | Yurt Spor'u kur (Ahmet) | 201 |
| 386 | Bucak United'ı kur (Mert) | 201 |
| 387 | Rakip ilanı, iki parça birden (Mert) | 400 squad_ad.invalid_slot |
| 388 | Rakip ilanı ver, sahamız yok (Mert) | 201 |
| 389 | Rakip bul (Ahmet) | 200 |
| 390 | Teklif, tanımadığın takıma doğrudan (Ahmet) | 403 squad_offer.not_reachable |
| 391 | Teklif gönder (Ahmet) | 201 |
| 392 | Kendi teklifini kabul et (Ahmet) | 404 squad_offer.not_found |
| 393 | Teklifler (Mert) | 200 |
| 394 | Teklifi kabul et (Mert) | 200 |
| 395 | Maçın rakibi (Mert) | 200 |
| 396 | Sahayı tuttum, tutacak takım değil (Mert) | 403 match.not_venue_booker |
| 397 | Sahayı tuttum (Ahmet) | 204 |
| 398 | Bağlı maçın saatini tek başına değiştir (Ahmet) | 409 match.change_needs_agreement |
| 399 | Saat değişikliği öner (Ahmet) | 204 |
| 400 | Değişikliği kabul et (Mert) | 204 |
| 401 | Maçın rakibi (Ahmet): saha yeniden tutulacak | 200 |
| 402 | Skoru onayla, maç bitmedi (Mert) | 409 stats.match_not_completed |
| 403 | Maçı iptal et (Ahmet) | 204 |
| 404 | Maçın rakibi (Mert): kalmadı | 204 |
| 405 | Rakip bul (Ahmet): Mert'in maçı arıyor | 200 |
| 406 | Rakip aramayı bırak (Mert) | 204 |
| 407 | Maçı iptal et (Mert) | 204 |
| 408 | Yurt Spor'u kapat (Ahmet) | 204 |
| 409 | Bucak United'ı kapat (Mert) | 204 |
| 410 | Yurt Spor'u kur (Ahmet) | 201 |
| 411 | Takıma başvur, ilan kapalı (Mert) | 409 squad.not_seeking_players |
| 412 | Topçu arıyoruz, mevkisiz (Ahmet) | 400 squad.invalid_positions |
| 413 | Topçu arıyoruz (Ahmet) | 204 |
| 414 | Takım bul (Mert) | 200 |
| 415 | Takıma başvur (Mert) | 201 |
| 416 | Aynı takıma yeniden başvur (Mert) | 409 squad.application_pending |
| 417 | Başvurular, yönetici değil (Mert) | 404 squad.not_found |
| 418 | Başvurular (Ahmet) | 200 |
| 419 | Başvuruyu geri al, başkasının (Ahmet) | 404 squad.application_not_found |
| 420 | Başvuruyu geri al (Mert) | 204 |
| 421 | Geri alınmış başvuruyu kabul et (Ahmet) | 404 squad.application_not_found |
| 422 | Yeniden başvur (Mert) | 201 |
| 423 | Takıma al (Ahmet) | 204 |
| 424 | Zaten üyesin (Mert) | 409 squad.already_member |
| 425 | İlanı kapat, üye (Mert) | 403 squad.not_manager |
| 426 | İlanı kapat (Ahmet) | 204 |
| 427 | Yurt Spor'u kapat (Ahmet) | 204 |
| 428 | Telefonda giriş (Ahmet) | 200 |
| 429 | Telefonda yenileme | 200 |
| 430 | Telefonda yenileme, token yok | 401 auth.refresh_invalid |
| 431 | Telefonda çıkış | 204 |
| 432 | Çıkıştan sonra yenileme | 401 auth.refresh_invalid |
| 433 | Misafir araması, ilçeyle | 200 |
| 434 | Misafir araması, bölgesiz | 400 match.search_area_required |
| 435 | Telefon kaydı, sunucuda Firebase ayarı yok | 503 phone.alerts_unavailable |
| 436 | Telefon kaydı, boş gövde | 400 phone.invalid |
| 437 | Telefonun bildirimleri, bilinmeyen anahtar | 401 phone.unknown |
| 438 | Telefonu unut, bilinmeyen anahtar | 204 |

Otomatik testlerin yerine geçmez (onlar `tests/` altında); demo, sunum ve elle deneme içindir.

**Maç sonrasının mutlu yolu burada yok.** Maç başlamadan tamamlanamaz, başlangıç da gelecekte olmak zorunda; collection
gerçek saatle koştuğu için tamamla → yoklama → puan akışını yalnızca hata ve erişim durumlarıyla dener (42–54). Mutlu yolu
Api testleri ileri alınabilen bir saatle (`TestClock`) uçtan uca kanıtlar. Elle denemek istersen: başlangıcı 1–2 dakika
sonrası olan bir maç aç, başlamasını bekle, sonra `POST …/complete`, `PUT …/attendance`, `POST …/ratings` gönder.

## Kullanım

1. API'yi çalıştır: `dotnet run --project src/Halisaha.Api --launch-profile https` (adres `https://localhost:7219`, web
   uygulamasıyla aynı adres; Dilim 17'den beri environment bunu kullanır). Geliştirme sertifikası: `dotnet dev-certs https --trust`.
   Postman sertifikayı yine tanımazsa Settings → General → **SSL certificate verification** kapalı olsun; Newman'da `--insecure`.
   Saha ve maç istekleri (8–26) için bir admin gerekir. Yoksa bir kez oluştur:
   `dotnet user-secrets set "Admin:Email" "admin@halisaha.local" --project src/Halisaha.Api`,
   `dotnet user-secrets set "Admin:Password" "<parola>" --project src/Halisaha.Api`,
   `dotnet run --project src/Halisaha.Api -- create-admin`. Aynı e-posta ve parolayı environment'taki
   `adminEmail` / `adminPassword` değerlerine yaz (repodaki dosyada bilerek boş: parola repoya girmez).
2. Postman → Import → bu klasördeki iki dosyayı seç.
3. Sağ üstten **Halısaha local** environment'ını seç.
4. Collection'a sağ tıkla → **Run collection**. Sıra önemli: 3. istek token'ı yazar, 5. istek onu kullanır.

**Çerezler (Session, 80–87).** Postman'in ve Newman'ın çerez kabı tek bir tarayıcı gibi davranır: en son kim giriş
yaptıysa (8. istekte admin, 27'de Mert) onun çerezini `/api/auth` isteklerine kendiliğinden ekler. Session
klasöründeki istekler kabı kapatır (`protocolProfileBehavior.disableCookies`) ve kimin çerezinin gittiğini `Cookie`
başlığıyla açıkça seçer (`refreshCookie`, `oldRefreshCookie`, `mertRefreshCookie`). Kap açık kalsaydı ikinci bir çerez
eklenir ve API ilkini okurdu: 3 Aralık'ta Newman'la ölçüldü, 80. istek Ahmet yerine Mert'in oturumunu yeniledi.
Aynı kural Selin'in parola ve yenileme isteklerinde de var (141, 142, 148). https'te çerez `Secure` kuralına da uyar; değeri
yine elle taşıyoruz.

**Yetki klasör düzeyinde.** Her klasör `Bearer {{accessToken}}` (Ahmet) taşır; istek bir şey söylemiyorsa onu miras alır.
Başka biri adına giden istek (`mertToken`, `adminToken`, `selinToken`) ya da anonim istek (`noauth`) kendi yetkisini taşır.

Komut satırından (Newman):

```
npx newman run docs/postman/halisaha.postman_collection.json -e docs/postman/halisaha-local.postman_environment.json --env-var adminEmail=admin@halisaha.local --env-var adminPassword=<parola> --insecure
```

## Veri

- Her çalıştırma `newman+<guid>@test.local` biçiminde yeni bir kullanıcı oluşturur; aynı veritabanında tekrar
  tekrar çalıştırılabilir, çakışma (409) olmaz. 2. istekteki 409 bilerek üretilir.
- İlçe: `districtId` = 15009 (Burdur / Merkez), seed verisinden. Environment'tan değiştirilebilir.
- Development veritabanında çalıştırırsan test kullanıcıları orada birikir; zararsızdır. Temizlemek istersen
  yalnızca bu collection'ın oluşturduğu kullanıcıları siler (profilleri cascade ile gider):

```sql
DELETE FROM "AspNetUsers" WHERE "Email" LIKE 'newman+%@test.local';
```

- 4. istek her çalıştırmada yeni kullanıcı için tek bir yanlış deneme yapar; hesap kilidine (5 deneme) ulaşmaz.
- Her register ve login bir oturum (refresh token ailesi) başlatır: bir çalıştırma 4 oturum açar. Ahmet'inki 83'te
  tekrar kullanım yüzünden, Mert'inki 85'te çıkışla iptal edilir. Satırlar kullanıcının bir sonraki girişinde ya da
  kullanıcıyla birlikte (cascade) silinir; Newman kullanıcıları bir daha giriş yapmadığı için birikir, zararsızdır.
- Yenileme ve çıkış IP başına dakikada 30 istekle sınırlı (ayrı kota). Bir çalıştırma 9 istek harcar (80, 82–87, 142,
  148); bir dakikada 3'ten fazla çalıştırırsan 429 `system.rate_limited` alırsın.
- Her çalıştırma "Newman Halısaha" adlı bir saha ekler ve pasife alır (saha silinmez, Karar 5). Development
  veritabanında birikir; listede görünmez çünkü pasif.
- Her çalıştırma "Newman Maç Sahası" adlı aktif bir saha ve iki gün sonrası için bir maç açar. Maçlar silinmez;
  başlangıç saati geçince aramadan kendiliğinden düşer (yalnızca başlamamış maçlar aranır).
- Her çalıştırma ikinci bir maç açar (42), Mert'i kabul eder ve sonunda iptal eder (54).
- Her çalıştırma üçüncü bir maç (60) ve Mert'in bir maçını (73) açar, ikisini de sonunda iptal eder (79, 76).
- Konum istekleri (88–90) anonim ve sınırsız: kayıt formu giriş yapmadan önce il ve ilçe listesini ister.
- Kodla oyuncu arama IP başına dakikada 20 istekle sınırlı (register ve login'den ayrı kota). Dilim 26'dan beri arkadaş
  isteği (kodla) de bu kotada. Bir çalıştırma 10 istek harcar (56–58, 196–199, 205, 218, 243); bir dakikada 2'den fazla
  çalıştırırsan 429 `system.rate_limited` alırsın.
- Arkadaşlık bağlantısının önizlemesi ve kabulü IP başına dakikada 20 istekle sınırlı (ayrı kota); bir çalıştırma 3 istek
  harcar (211, 212, 214).
- Her çalıştırma admin listesine bir bildirim ekler (220) ve incelendi işaretler (224). Bildirimler 180 gün sonra silinir.
- Dilim 26 Parti 2: her çalıştırma kadro kartından bir bildirim daha ekler (235), Mert'i askıya alır (239) ve askıyı kaldırır
  (245). Askı kaydı kaldırıldıktan bir yıl sonra silinir; dayanak bildirimi kayıtla birlikte kalır. Mert'e iki mail gider (Mailpit).
  Mert'in iki girişi (241, 247) register/login kotasından: bir çalıştırma artık 19 istek harcar.
- Arama istekleri (23–26) `POST`: konum URL'de değil gövdede gider, sunucu ve proxy loglarına yazılmaz.
- Her çalıştırma ikinci bir oyuncu (`newman+<guid>@test.local`, "Mert Kaya") kaydeder ve 17. istekte açılan maçı
  sonunda iptal eder: iptal edilen maç aramada görünmez.
- Register ve login IP başına dakikada 20 istekle sınırlı (ortak kota; Dilim 17'den beri parola değiştirme ve hesap silme,
  Dilim 23a'dan beri maildeki bağlantıyla yeni parola da bu kotada). Bir çalıştırma 19 istek harcar (admin login, Mert'in ve
  Selin'in kaydı, 136–151'deki parola, giriş ve silme istekleri, 193–194, 241 ve 247 dahil): **bir dakikada bir çalıştırma.** İkincisi 429 `system.rate_limited` alır; `Retry-After` kadar bekle.
- Her çalıştırma +1'li bir maç açar (123), kadrosunu düzenler ve dengelemeyi dener (133–134) ve sonunda iptal eder (135). +1 adları soyadı kısaltılmış
  saklanır ("Eren Erdem" → "Eren E."); ad yazıldığı gibi kalır, büyük harfe çevrilmez.
- Her çalıştırma üçüncü bir oyuncu (Selin) kaydeder ve sonunda **hesabını siler** (149): satır silinmez, anonimleşir
  ("Silinmiş oyuncu", e-posta `deleted-<id>@invalid`). Bu yüzden yukarıdaki `DELETE … LIKE 'newman+%'` onu bulmaz;
  zararsızdır, kimseye ait veri taşımaz.
- Her çalıştırma maç sonrası denemeleri için bir maç açar (173) ve sonunda iptal eder (189). Maçı tamamlamak, puan ve
  MVP'nin başarılı yolu zaman ister (maç başlamış olmalı); onları Api testleri sahte saatle dener. 186 Mert'in profilinde
  "kadroda maç · MVP"yi açar.
- Parolamı unuttum (190–192) IP başına dakikada 5 istekle sınırlı (ayrı kota) ve aynı adrese dakikada bir mail; bir çalıştırma
  3 istek harcar. 191 Development'ta Mailpit'e bir mail bırakır (Mailpit kapalıysa API log'a uyarı yazar, cevap yine 202).
- İlan çözümleme (152–154) IP başına dakikada 10 istek ve uygulama çapında günde `Ai:DailyLimit` (80) çözümle sınırlı; bir
  çalıştırma 1 çözüm harcar (153). Anahtar yoksa 153 `503 ai.unavailable` döner ve test yine geçer. Anahtarsız denemek için
  Development'ta `Ai__Provider=Fake` (kurallı taklit, gerçek model değil).
- Dilim 27: müsaitlik ve havuz uçları (250–256, 258, 260–261, 264, 268, 270–272) IP başına dakikada 30 istekle sınırlı (ayrı
  kota); bir çalıştırma 15 istek harcar. Her çalıştırma iki havuz maçı açar (257, 265) ve sonunda iptal eder (273–274); 259'dan
  sonra Ahmet'in Mert'e engeli kalkar (235'teki bildirim engelle birlikteydi). Mert'in müsaitliği sonunda kapatılır (270);
  bırakılsa bile seçtiği günün ertesi gece yarısı biter ve temizlik işi siler.
- Dilim 32–33: sohbet (293–314) kendi maçını açar ve iptal eder. Mesaj sınırı kişi başına dakikada 20; bir çalıştırma Ahmet'ten 1,
  Mert'ten 1 mesaj harcar. Mesajlar maçtan 30 gün sonra silinir. Arkadaşa mesaj, engel ve bildirmenin başarılı yolu Api testlerinde.
  Canlı bağlantı (`/api/live`, WebSocket) burada denenmez: `LiveConnectionTests`.
- Dilim 34: 316–318 gün süzgeci ve ücret sınırı; kayıt bırakmaz. 17. istekteki maç 350 TL ile açılır.
- Dilim 35: 319–325 haftalık maç anahtarı; açtığı maçın tekrarını kapatır ve iptal eder, geriye yeni hafta bırakmaz. Yeni haftanın
  açılması saat ister: `WeeklyMatchEndpointTests`.
- Dilim 36a: 326–331 yönetici paneli; yalnızca okur, 331 de kayıt bırakmaz.
- Dilim 36b ve 36c: 332–347; her koşu bir öneri, bir kapalı saha ve işlem kaydı satırları bırakır.
- Dilim 37 ve 38: 348–358; açtığı maçı iptal eder. Google'a gidiş ve dönüş burada denenmez (tarayıcı ve gerçek hesap ister):
  `GoogleSignInEndpointTests`. 349 kota harcar: bir çalıştırma artık giriş kotasından 20 istek kullanır, **iki çalıştırma arasında bir dakika bekle.**
- Karar 42: 359–384 kalıcı takım; açtığı maçı iptal eder, takımı kapatır (satır silinmez). Bağlantı önizlemesi ve kabulü arkadaş
  bağlantısının kotasından 2 istek harcar.
- Karar 42, Paket 2: 385–409 rakip bulma; Ahmet'in ve Mert'in birer takımıyla. Açtığı maçları iptal eder, takımları kapatır.
- Karar 42, Paket 3: 410–427 topçu arıyoruz ve takıma başvuru; Ahmet'in takımı, başvuran Mert. Takımı kapatır.
- Mobil oturum: 428–432 telefonun oturum uçları; açtığı oturumu kapatır.
- Misafir araması: 433–434 girişsiz; kişi bilgisi gelmediğini de denetler.
- Telefon bildirimi: 435–438 girişsiz. Yerelde Firebase ayarı olmadığı için kayıt 503 verir; olumlu yol `PhoneAlertEndpointTests`'te.

# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: discounts\discount-approval.spec.ts >> DX-05 server refuses a cashier discount with no approver and one above 20%
- Location: tests\discounts\discount-approval.spec.ts:46:1

# Error details

```
TypeError: Cannot read properties of undefined (reading 'price')
```

# Page snapshot

```yaml
- generic [ref=e2]:
  - banner [ref=e4]:
    - generic [ref=e5]:
      - generic [ref=e6]: 
      - generic [ref=e7]:
        - generic [ref=e8]: E2E Pharmacy
        - generic [ref=e9]: Till 1
    - generic [ref=e10]: Shift open
    - generic [ref=e11]:
      - generic [ref=e12]: 
      - text: Online
    - generic [ref=e13]:
      - generic [ref=e14]: 
      - text: E2E Cashier
    - navigation [ref=e15]:
      - link "Sell" [ref=e16] [cursor=pointer]:
        - /url: pos/sell
        - generic [ref=e17]: 
      - link "Shift" [ref=e19] [cursor=pointer]:
        - /url: pos/shift
        - generic [ref=e20]: 
      - link "History" [ref=e22] [cursor=pointer]:
        - /url: pos/history
        - generic [ref=e23]: 
      - link "Settings" [ref=e25] [cursor=pointer]:
        - /url: pos/settings
        - generic [ref=e26]: 
      - button "Lock" [ref=e27] [cursor=pointer]:
        - generic [ref=e28]: 
  - main [ref=e30]:
    - generic [ref=e32]:
      - region "Products" [ref=e33]:
        - generic [ref=e34]:
          - textbox "Search products" [active] [ref=e37]:
            - /placeholder: Search name, SKU or scan a barcode  (F2)
          - tablist [ref=e38]:
            - tab " Favourites" [ref=e39] [cursor=pointer]:
              - generic [ref=e40]: 
              - text: Favourites
            - tab "All" [ref=e41] [cursor=pointer]
            - tab "Finished Goods" [ref=e42] [cursor=pointer]
            - tab "Medicine" [ref=e43] [cursor=pointer]
          - generic [ref=e44]:
            - button "Abidol 500 35.00 Paracetamol 500 mg · Tablet  Out of stock" [ref=e45] [cursor=pointer]:
              - generic [ref=e46]: Abidol 500
              - generic [ref=e47]: "35.00"
              - generic [ref=e48]: Paracetamol 500 mg · Tablet
              - generic [ref=e49]:
                - generic [ref=e50]: 
                - text: Out of stock
            - button "AC Plain Item 100.00 488 in stock" [ref=e51] [cursor=pointer]:
              - generic [ref=e52]: AC Plain Item
              - generic [ref=e53]: "100.00"
              - generic [ref=e54]: 488 in stock
            - button "AC Plain Item B 250.00 496 in stock" [ref=e55] [cursor=pointer]:
              - generic [ref=e56]: AC Plain Item B
              - generic [ref=e57]: "250.00"
              - generic [ref=e58]: 496 in stock
            - button "Augmentin 625 mg 450.00 Amoxicillin + Clavulanic acid 500 mg + 125 mg · Tablet 40 in stock" [ref=e59] [cursor=pointer]:
              - generic [ref=e60]: Augmentin 625 mg
              - generic [ref=e61]: "450.00"
              - generic [ref=e62]: Amoxicillin + Clavulanic acid 500 mg + 125 mg · Tablet
              - generic [ref=e63]: 40 in stock
            - button "BO Amoxil 250 mg Capsule 90.00 Amoxicillin 250 mg · Capsule 196 in stock" [ref=e64] [cursor=pointer]:
              - generic [ref=e65]: BO Amoxil 250 mg Capsule
              - generic [ref=e66]: "90.00"
              - generic [ref=e67]: Amoxicillin 250 mg · Capsule
              - generic [ref=e68]: 196 in stock
            - button "BO Aspirin Protect 100 mg 25.00 Aspirin 100 mg · Tablet Exp 6 Jan 2027 8 in stock" [ref=e69] [cursor=pointer]:
              - generic [ref=e70]: BO Aspirin Protect 100 mg
              - generic [ref=e71]: "25.00"
              - generic [ref=e72]: Aspirin 100 mg · Tablet
              - generic [ref=e73]: Exp 6 Jan 2027
              - generic [ref=e74]: 8 in stock
            - button "BO Flagyl 400 mg Tablet 55.00 Metronidazole 400 mg · Tablet 25 in stock" [ref=e75] [cursor=pointer]:
              - generic [ref=e76]: BO Flagyl 400 mg Tablet
              - generic [ref=e77]: "55.00"
              - generic [ref=e78]: Metronidazole 400 mg · Tablet
              - generic [ref=e79]: 25 in stock
            - button "BO Lasix 40 mg Tablet 30.00 Furosemide 40 mg · Tablet 40 in stock" [ref=e80] [cursor=pointer]:
              - generic [ref=e81]: BO Lasix 40 mg Tablet
              - generic [ref=e82]: "30.00"
              - generic [ref=e83]: Furosemide 40 mg · Tablet
              - generic [ref=e84]: 40 in stock
            - button "BO Voltral 50 mg Tablet 70.00 Diclofenac 50 mg · Tablet  Out of stock" [ref=e85] [cursor=pointer]:
              - generic [ref=e86]: BO Voltral 50 mg Tablet
              - generic [ref=e87]: "70.00"
              - generic [ref=e88]: Diclofenac 50 mg · Tablet
              - generic [ref=e89]:
                - generic [ref=e90]: 
                - text: Out of stock
            - button "BO Zyrtec 10 mg Tablet 60.00 Cetirizine 10 mg · Tablet 20 in stock" [ref=e91] [cursor=pointer]:
              - generic [ref=e92]: BO Zyrtec 10 mg Tablet
              - generic [ref=e93]: "60.00"
              - generic [ref=e94]: Cetirizine 10 mg · Tablet
              - generic [ref=e95]: 20 in stock
            - button "Brufen 400 mg 80.00 Ibuprofen 400 mg · Tablet  Expired" [ref=e96] [cursor=pointer]:
              - generic [ref=e97]: Brufen 400 mg
              - generic [ref=e98]: "80.00"
              - generic [ref=e99]: Ibuprofen 400 mg · Tablet
              - generic [ref=e100]:
                - generic [ref=e101]: 
                - text: Expired
            - button "Calpol 500 40.00 Paracetamol 500 mg · Tablet 30 in stock" [ref=e102] [cursor=pointer]:
              - generic [ref=e103]: Calpol 500
              - generic [ref=e104]: "40.00"
              - generic [ref=e105]: Paracetamol 500 mg · Tablet
              - generic [ref=e106]: 30 in stock
            - button "Calpol Syrup 120.00 Paracetamol 120 mg/5 ml · Syrup  Out of stock" [ref=e107] [cursor=pointer]:
              - generic [ref=e108]: Calpol Syrup
              - generic [ref=e109]: "120.00"
              - generic [ref=e110]: Paracetamol 120 mg/5 ml · Syrup
              - generic [ref=e111]:
                - generic [ref=e112]: 
                - text: Out of stock
            - button "Consultation 500.00 Not stock-tracked" [ref=e113] [cursor=pointer]:
              - generic [ref=e114]: Consultation
              - generic [ref=e115]: "500.00"
              - generic [ref=e116]: Not stock-tracked
            - button "Disprin 300 mg 20.00 Aspirin 300 mg · Tablet  Out of stock" [ref=e117] [cursor=pointer]:
              - generic [ref=e118]: Disprin 300 mg
              - generic [ref=e119]: "20.00"
              - generic [ref=e120]: Aspirin 300 mg · Tablet
              - generic [ref=e121]:
                - generic [ref=e122]: 
                - text: Out of stock
            - button "OF Brufen Test 200.00 OF Generic OF2 10 mg · Tablet 5,998 in stock" [ref=e123] [cursor=pointer]:
              - generic [ref=e124]: OF Brufen Test
              - generic [ref=e125]: "200.00"
              - generic [ref=e126]: OF Generic OF2 10 mg · Tablet
              - generic [ref=e127]: 5,998 in stock
            - button "OF Count 103015 60.00 OF Generic OF4 10 mg · Tablet  Out of stock" [ref=e128] [cursor=pointer]:
              - generic [ref=e129]: OF Count 103015
              - generic [ref=e130]: "60.00"
              - generic [ref=e131]: OF Generic OF4 10 mg · Tablet
              - generic [ref=e132]:
                - generic [ref=e133]: 
                - text: Out of stock
            - button "OF Count 919254 60.00 OF Generic OF4 10 mg · Tablet 5 in stock" [ref=e134] [cursor=pointer]:
              - generic [ref=e135]: OF Count 919254
              - generic [ref=e136]: "60.00"
              - generic [ref=e137]: OF Generic OF4 10 mg · Tablet
              - generic [ref=e138]: 5 in stock
            - button "OF Credit 103015 300.00 OF Generic OF5 10 mg · Tablet 498 in stock" [ref=e139] [cursor=pointer]:
              - generic [ref=e140]: OF Credit 103015
              - generic [ref=e141]: "300.00"
              - generic [ref=e142]: OF Generic OF5 10 mg · Tablet
              - generic [ref=e143]: 498 in stock
            - button "OF Credit 919254 300.00 OF Generic OF5 10 mg · Tablet 500 in stock" [ref=e144] [cursor=pointer]:
              - generic [ref=e145]: OF Credit 919254
              - generic [ref=e146]: "300.00"
              - generic [ref=e147]: OF Generic OF5 10 mg · Tablet
              - generic [ref=e148]: 500 in stock
            - button "OF Expiring 103015 80.00 OF Generic OF3 10 mg · Tablet  Expired" [ref=e149] [cursor=pointer]:
              - generic [ref=e150]: OF Expiring 103015
              - generic [ref=e151]: "80.00"
              - generic [ref=e152]: OF Generic OF3 10 mg · Tablet
              - generic [ref=e153]:
                - generic [ref=e154]: 
                - text: Expired
            - button "OF Expiring 919254 80.00 OF Generic OF3 10 mg · Tablet Exp 19 Dec 2026 100 in stock" [ref=e155] [cursor=pointer]:
              - generic [ref=e156]: OF Expiring 919254
              - generic [ref=e157]: "80.00"
              - generic [ref=e158]: OF Generic OF3 10 mg · Tablet
              - generic [ref=e159]: Exp 19 Dec 2026
              - generic [ref=e160]: 100 in stock
            - button "OF Fefo 103015 70.00 OF Generic OF6 10 mg · Tablet 49 in stock" [ref=e161] [cursor=pointer]:
              - generic [ref=e162]: OF Fefo 103015
              - generic [ref=e163]: "70.00"
              - generic [ref=e164]: OF Generic OF6 10 mg · Tablet
              - generic [ref=e165]: 49 in stock
            - button "OF Fefo 919254 70.00 OF Generic OF6 10 mg · Tablet Exp 16 Jan 2027 70 in stock" [ref=e166] [cursor=pointer]:
              - generic [ref=e167]: OF Fefo 919254
              - generic [ref=e168]: "70.00"
              - generic [ref=e169]: OF Generic OF6 10 mg · Tablet
              - generic [ref=e170]: Exp 16 Jan 2027
              - generic [ref=e171]: 70 in stock
            - button "OF Panadol Test 100.00 OF Generic OF1 10 mg · Tablet 5,978 in stock" [ref=e172] [cursor=pointer]:
              - generic [ref=e173]: OF Panadol Test
              - generic [ref=e174]: "100.00"
              - generic [ref=e175]: OF Generic OF1 10 mg · Tablet
              - generic [ref=e176]: 5,978 in stock
            - button "OF Svc 01 10.00 Not stock-tracked" [ref=e177] [cursor=pointer]:
              - generic [ref=e178]: OF Svc 01
              - generic [ref=e179]: "10.00"
              - generic [ref=e180]: Not stock-tracked
            - button "OF Svc 02 11.00 Not stock-tracked" [ref=e181] [cursor=pointer]:
              - generic [ref=e182]: OF Svc 02
              - generic [ref=e183]: "11.00"
              - generic [ref=e184]: Not stock-tracked
            - button "OF Svc 03 12.00 Not stock-tracked" [ref=e185] [cursor=pointer]:
              - generic [ref=e186]: OF Svc 03
              - generic [ref=e187]: "12.00"
              - generic [ref=e188]: Not stock-tracked
            - button "OF Svc 04 13.00 Not stock-tracked" [ref=e189] [cursor=pointer]:
              - generic [ref=e190]: OF Svc 04
              - generic [ref=e191]: "13.00"
              - generic [ref=e192]: Not stock-tracked
            - button "OF Svc 05 14.00 Not stock-tracked" [ref=e193] [cursor=pointer]:
              - generic [ref=e194]: OF Svc 05
              - generic [ref=e195]: "14.00"
              - generic [ref=e196]: Not stock-tracked
            - button "OF Svc 06 15.00 Not stock-tracked" [ref=e197] [cursor=pointer]:
              - generic [ref=e198]: OF Svc 06
              - generic [ref=e199]: "15.00"
              - generic [ref=e200]: Not stock-tracked
            - button "OF Svc 07 16.00 Not stock-tracked" [ref=e201] [cursor=pointer]:
              - generic [ref=e202]: OF Svc 07
              - generic [ref=e203]: "16.00"
              - generic [ref=e204]: Not stock-tracked
            - button "OF Svc 08 17.00 Not stock-tracked" [ref=e205] [cursor=pointer]:
              - generic [ref=e206]: OF Svc 08
              - generic [ref=e207]: "17.00"
              - generic [ref=e208]: Not stock-tracked
            - button "OF Svc 09 18.00 Not stock-tracked" [ref=e209] [cursor=pointer]:
              - generic [ref=e210]: OF Svc 09
              - generic [ref=e211]: "18.00"
              - generic [ref=e212]: Not stock-tracked
            - button "OF Svc 10 19.00 Not stock-tracked" [ref=e213] [cursor=pointer]:
              - generic [ref=e214]: OF Svc 10
              - generic [ref=e215]: "19.00"
              - generic [ref=e216]: Not stock-tracked
            - button "OF Svc 11 20.00 Not stock-tracked" [ref=e217] [cursor=pointer]:
              - generic [ref=e218]: OF Svc 11
              - generic [ref=e219]: "20.00"
              - generic [ref=e220]: Not stock-tracked
            - button "OF Svc 12 21.00 Not stock-tracked" [ref=e221] [cursor=pointer]:
              - generic [ref=e222]: OF Svc 12
              - generic [ref=e223]: "21.00"
              - generic [ref=e224]: Not stock-tracked
            - button "OF Svc 13 22.00 Not stock-tracked" [ref=e225] [cursor=pointer]:
              - generic [ref=e226]: OF Svc 13
              - generic [ref=e227]: "22.00"
              - generic [ref=e228]: Not stock-tracked
            - button "OF Svc 14 23.00 Not stock-tracked" [ref=e229] [cursor=pointer]:
              - generic [ref=e230]: OF Svc 14
              - generic [ref=e231]: "23.00"
              - generic [ref=e232]: Not stock-tracked
            - button "OF Svc 15 24.00 Not stock-tracked" [ref=e233] [cursor=pointer]:
              - generic [ref=e234]: OF Svc 15
              - generic [ref=e235]: "24.00"
              - generic [ref=e236]: Not stock-tracked
            - button "OF Svc 16 25.00 Not stock-tracked" [ref=e237] [cursor=pointer]:
              - generic [ref=e238]: OF Svc 16
              - generic [ref=e239]: "25.00"
              - generic [ref=e240]: Not stock-tracked
            - button "OF Svc 17 26.00 Not stock-tracked" [ref=e241] [cursor=pointer]:
              - generic [ref=e242]: OF Svc 17
              - generic [ref=e243]: "26.00"
              - generic [ref=e244]: Not stock-tracked
            - button "OF Svc 18 27.00 Not stock-tracked" [ref=e245] [cursor=pointer]:
              - generic [ref=e246]: OF Svc 18
              - generic [ref=e247]: "27.00"
              - generic [ref=e248]: Not stock-tracked
            - button "OF Svc 19 28.00 Not stock-tracked" [ref=e249] [cursor=pointer]:
              - generic [ref=e250]: OF Svc 19
              - generic [ref=e251]: "28.00"
              - generic [ref=e252]: Not stock-tracked
            - button "OF Svc 20 29.00 Not stock-tracked" [ref=e253] [cursor=pointer]:
              - generic [ref=e254]: OF Svc 20
              - generic [ref=e255]: "29.00"
              - generic [ref=e256]: Not stock-tracked
            - button "OF Svc 21 30.00 Not stock-tracked" [ref=e257] [cursor=pointer]:
              - generic [ref=e258]: OF Svc 21
              - generic [ref=e259]: "30.00"
              - generic [ref=e260]: Not stock-tracked
            - button "OF Svc 22 31.00 Not stock-tracked" [ref=e261] [cursor=pointer]:
              - generic [ref=e262]: OF Svc 22
              - generic [ref=e263]: "31.00"
              - generic [ref=e264]: Not stock-tracked
            - button "OF Svc 23 32.00 Not stock-tracked" [ref=e265] [cursor=pointer]:
              - generic [ref=e266]: OF Svc 23
              - generic [ref=e267]: "32.00"
              - generic [ref=e268]: Not stock-tracked
            - button "OF Svc 24 33.00 Not stock-tracked" [ref=e269] [cursor=pointer]:
              - generic [ref=e270]: OF Svc 24
              - generic [ref=e271]: "33.00"
              - generic [ref=e272]: Not stock-tracked
            - button "OF Svc 25 34.00 Not stock-tracked" [ref=e273] [cursor=pointer]:
              - generic [ref=e274]: OF Svc 25
              - generic [ref=e275]: "34.00"
              - generic [ref=e276]: Not stock-tracked
            - button "OF Svc 26 35.00 Not stock-tracked" [ref=e277] [cursor=pointer]:
              - generic [ref=e278]: OF Svc 26
              - generic [ref=e279]: "35.00"
              - generic [ref=e280]: Not stock-tracked
            - button "OF Svc 27 36.00 Not stock-tracked" [ref=e281] [cursor=pointer]:
              - generic [ref=e282]: OF Svc 27
              - generic [ref=e283]: "36.00"
              - generic [ref=e284]: Not stock-tracked
            - button "OF Svc 28 37.00 Not stock-tracked" [ref=e285] [cursor=pointer]:
              - generic [ref=e286]: OF Svc 28
              - generic [ref=e287]: "37.00"
              - generic [ref=e288]: Not stock-tracked
            - button "OF Svc 29 38.00 Not stock-tracked" [ref=e289] [cursor=pointer]:
              - generic [ref=e290]: OF Svc 29
              - generic [ref=e291]: "38.00"
              - generic [ref=e292]: Not stock-tracked
            - button "OF Svc 30 39.00 Not stock-tracked" [ref=e293] [cursor=pointer]:
              - generic [ref=e294]: OF Svc 30
              - generic [ref=e295]: "39.00"
              - generic [ref=e296]: Not stock-tracked
            - button "OF Svc 31 40.00 Not stock-tracked" [ref=e297] [cursor=pointer]:
              - generic [ref=e298]: OF Svc 31
              - generic [ref=e299]: "40.00"
              - generic [ref=e300]: Not stock-tracked
            - button "OF Svc 32 41.00 Not stock-tracked" [ref=e301] [cursor=pointer]:
              - generic [ref=e302]: OF Svc 32
              - generic [ref=e303]: "41.00"
              - generic [ref=e304]: Not stock-tracked
            - button "OF Svc 33 42.00 Not stock-tracked" [ref=e305] [cursor=pointer]:
              - generic [ref=e306]: OF Svc 33
              - generic [ref=e307]: "42.00"
              - generic [ref=e308]: Not stock-tracked
            - button "OF Svc 34 43.00 Not stock-tracked" [ref=e309] [cursor=pointer]:
              - generic [ref=e310]: OF Svc 34
              - generic [ref=e311]: "43.00"
              - generic [ref=e312]: Not stock-tracked
            - button "OF Svc 35 44.00 Not stock-tracked" [ref=e313] [cursor=pointer]:
              - generic [ref=e314]: OF Svc 35
              - generic [ref=e315]: "44.00"
              - generic [ref=e316]: Not stock-tracked
            - button "OF Svc 36 45.00 Not stock-tracked" [ref=e317] [cursor=pointer]:
              - generic [ref=e318]: OF Svc 36
              - generic [ref=e319]: "45.00"
              - generic [ref=e320]: Not stock-tracked
            - button "OF Svc 37 46.00 Not stock-tracked" [ref=e321] [cursor=pointer]:
              - generic [ref=e322]: OF Svc 37
              - generic [ref=e323]: "46.00"
              - generic [ref=e324]: Not stock-tracked
            - button "OF Svc 38 47.00 Not stock-tracked" [ref=e325] [cursor=pointer]:
              - generic [ref=e326]: OF Svc 38
              - generic [ref=e327]: "47.00"
              - generic [ref=e328]: Not stock-tracked
            - button "OF Svc 39 48.00 Not stock-tracked" [ref=e329] [cursor=pointer]:
              - generic [ref=e330]: OF Svc 39
              - generic [ref=e331]: "48.00"
              - generic [ref=e332]: Not stock-tracked
            - button "OF Svc 40 49.00 Not stock-tracked" [ref=e333] [cursor=pointer]:
              - generic [ref=e334]: OF Svc 40
              - generic [ref=e335]: "49.00"
              - generic [ref=e336]: Not stock-tracked
            - button "OF Svc 41 50.00 Not stock-tracked" [ref=e337] [cursor=pointer]:
              - generic [ref=e338]: OF Svc 41
              - generic [ref=e339]: "50.00"
              - generic [ref=e340]: Not stock-tracked
            - button "OF Svc 42 51.00 Not stock-tracked" [ref=e341] [cursor=pointer]:
              - generic [ref=e342]: OF Svc 42
              - generic [ref=e343]: "51.00"
              - generic [ref=e344]: Not stock-tracked
            - button "OF Svc 43 52.00 Not stock-tracked" [ref=e345] [cursor=pointer]:
              - generic [ref=e346]: OF Svc 43
              - generic [ref=e347]: "52.00"
              - generic [ref=e348]: Not stock-tracked
            - button "OF Svc 44 53.00 Not stock-tracked" [ref=e349] [cursor=pointer]:
              - generic [ref=e350]: OF Svc 44
              - generic [ref=e351]: "53.00"
              - generic [ref=e352]: Not stock-tracked
            - button "OF Svc 45 54.00 Not stock-tracked" [ref=e353] [cursor=pointer]:
              - generic [ref=e354]: OF Svc 45
              - generic [ref=e355]: "54.00"
              - generic [ref=e356]: Not stock-tracked
            - button "OF Svc 46 55.00 Not stock-tracked" [ref=e357] [cursor=pointer]:
              - generic [ref=e358]: OF Svc 46
              - generic [ref=e359]: "55.00"
              - generic [ref=e360]: Not stock-tracked
            - button "OF Svc 47 56.00 Not stock-tracked" [ref=e361] [cursor=pointer]:
              - generic [ref=e362]: OF Svc 47
              - generic [ref=e363]: "56.00"
              - generic [ref=e364]: Not stock-tracked
            - button "OF Svc 48 57.00 Not stock-tracked" [ref=e365] [cursor=pointer]:
              - generic [ref=e366]: OF Svc 48
              - generic [ref=e367]: "57.00"
              - generic [ref=e368]: Not stock-tracked
            - button "OF Svc 49 58.00 Not stock-tracked" [ref=e369] [cursor=pointer]:
              - generic [ref=e370]: OF Svc 49
              - generic [ref=e371]: "58.00"
              - generic [ref=e372]: Not stock-tracked
            - button "OF Svc 50 59.00 Not stock-tracked" [ref=e373] [cursor=pointer]:
              - generic [ref=e374]: OF Svc 50
              - generic [ref=e375]: "59.00"
              - generic [ref=e376]: Not stock-tracked
            - button "OF Svc 51 60.00 Not stock-tracked" [ref=e377] [cursor=pointer]:
              - generic [ref=e378]: OF Svc 51
              - generic [ref=e379]: "60.00"
              - generic [ref=e380]: Not stock-tracked
            - button "OF Svc 52 61.00 Not stock-tracked" [ref=e381] [cursor=pointer]:
              - generic [ref=e382]: OF Svc 52
              - generic [ref=e383]: "61.00"
              - generic [ref=e384]: Not stock-tracked
            - button "OF Svc 53 62.00 Not stock-tracked" [ref=e385] [cursor=pointer]:
              - generic [ref=e386]: OF Svc 53
              - generic [ref=e387]: "62.00"
              - generic [ref=e388]: Not stock-tracked
            - button "OF Svc 54 63.00 Not stock-tracked" [ref=e389] [cursor=pointer]:
              - generic [ref=e390]: OF Svc 54
              - generic [ref=e391]: "63.00"
              - generic [ref=e392]: Not stock-tracked
            - button "OF Svc 55 64.00 Not stock-tracked" [ref=e393] [cursor=pointer]:
              - generic [ref=e394]: OF Svc 55
              - generic [ref=e395]: "64.00"
              - generic [ref=e396]: Not stock-tracked
            - button "OF Svc 56 65.00 Not stock-tracked" [ref=e397] [cursor=pointer]:
              - generic [ref=e398]: OF Svc 56
              - generic [ref=e399]: "65.00"
              - generic [ref=e400]: Not stock-tracked
            - button "OF Svc 57 66.00 Not stock-tracked" [ref=e401] [cursor=pointer]:
              - generic [ref=e402]: OF Svc 57
              - generic [ref=e403]: "66.00"
              - generic [ref=e404]: Not stock-tracked
            - button "OF Svc 58 67.00 Not stock-tracked" [ref=e405] [cursor=pointer]:
              - generic [ref=e406]: OF Svc 58
              - generic [ref=e407]: "67.00"
              - generic [ref=e408]: Not stock-tracked
            - button "OF Svc 59 68.00 Not stock-tracked" [ref=e409] [cursor=pointer]:
              - generic [ref=e410]: OF Svc 59
              - generic [ref=e411]: "68.00"
              - generic [ref=e412]: Not stock-tracked
            - button "OF Svc 60 69.00 Not stock-tracked" [ref=e413] [cursor=pointer]:
              - generic [ref=e414]: OF Svc 60
              - generic [ref=e415]: "69.00"
              - generic [ref=e416]: Not stock-tracked
            - button "Panadol 500 mg Tablet 50.00 Paracetamol 500 mg · Tablet Exp 16 Jan 2027 66.4 in stock" [ref=e417] [cursor=pointer]:
              - generic [ref=e418]: Panadol 500 mg Tablet
              - generic [ref=e419]: "50.00"
              - generic [ref=e420]: Paracetamol 500 mg · Tablet
              - generic [ref=e421]: Exp 16 Jan 2027
              - generic [ref=e422]: 66.4 in stock
            - button "PY Alpha 100 100.00 PYgenericPY1 10 mg · Tablet 2,966 in stock" [ref=e423] [cursor=pointer]:
              - generic [ref=e424]: PY Alpha 100
              - generic [ref=e425]: "100.00"
              - generic [ref=e426]: PYgenericPY1 10 mg · Tablet
              - generic [ref=e427]: 2,966 in stock
            - button "PY Beta 500 500.00 PYgenericPY2 10 mg · Tablet 2,988 in stock" [ref=e428] [cursor=pointer]:
              - generic [ref=e429]: PY Beta 500
              - generic [ref=e430]: "500.00"
              - generic [ref=e431]: PYgenericPY2 10 mg · Tablet
              - generic [ref=e432]: 2,988 in stock
            - button "PY Delta 1000 1,000.00 PYgenericPY4 10 mg · Tablet 3,000 in stock" [ref=e433] [cursor=pointer]:
              - generic [ref=e434]: PY Delta 1000
              - generic [ref=e435]: 1,000.00
              - generic [ref=e436]: PYgenericPY4 10 mg · Tablet
              - generic [ref=e437]: 3,000 in stock
            - button "PY Gamma 250 250.00 PYgenericPY3 10 mg · Tablet 2,996 in stock" [ref=e438] [cursor=pointer]:
              - generic [ref=e439]: PY Gamma 250
              - generic [ref=e440]: "250.00"
              - generic [ref=e441]: PYgenericPY3 10 mg · Tablet
              - generic [ref=e442]: 2,996 in stock
            - button "RT Batchmed sny3la6go 200.00 RTGenericsny3la6go 10 mg · Tablet Exp 17 Jan 2027 55 in stock" [ref=e443] [cursor=pointer]:
              - generic [ref=e444]: RT Batchmed sny3la6go
              - generic [ref=e445]: "200.00"
              - generic [ref=e446]: RTGenericsny3la6go 10 mg · Tablet
              - generic [ref=e447]: Exp 17 Jan 2027
              - generic [ref=e448]: 55 in stock
            - button "RT Batchmed x2kbz69 200.00 RTGenericx2kbz69 10 mg · Tablet Exp 16 Jan 2027 55 in stock" [ref=e449] [cursor=pointer]:
              - generic [ref=e450]: RT Batchmed x2kbz69
              - generic [ref=e451]: "200.00"
              - generic [ref=e452]: RTGenericx2kbz69 10 mg · Tablet
              - generic [ref=e453]: Exp 16 Jan 2027
              - generic [ref=e454]: 55 in stock
            - button "RT Batchmed x6i5c3wmk 200.00 RTGenericx6i5c3wmk 10 mg · Tablet Exp 16 Jan 2027 55 in stock" [ref=e455] [cursor=pointer]:
              - generic [ref=e456]: RT Batchmed x6i5c3wmk
              - generic [ref=e457]: "200.00"
              - generic [ref=e458]: RTGenericx6i5c3wmk 10 mg · Tablet
              - generic [ref=e459]: Exp 16 Jan 2027
              - generic [ref=e460]: 55 in stock
            - button "RT Batchmed xj7ht4q7z 200.00 RTGenericxj7ht4q7z 10 mg · Tablet Exp 16 Jan 2027 55 in stock" [ref=e461] [cursor=pointer]:
              - generic [ref=e462]: RT Batchmed xj7ht4q7z
              - generic [ref=e463]: "200.00"
              - generic [ref=e464]: RTGenericxj7ht4q7z 10 mg · Tablet
              - generic [ref=e465]: Exp 16 Jan 2027
              - generic [ref=e466]: 55 in stock
            - button "RT Batchmed y1q9m5fre 200.00 RTGenericy1q9m5fre 10 mg · Tablet Exp 16 Jan 2027 55 in stock" [ref=e467] [cursor=pointer]:
              - generic [ref=e468]: RT Batchmed y1q9m5fre
              - generic [ref=e469]: "200.00"
              - generic [ref=e470]: RTGenericy1q9m5fre 10 mg · Tablet
              - generic [ref=e471]: Exp 16 Jan 2027
              - generic [ref=e472]: 55 in stock
            - button "RT Batchmed yruzds4w7 200.00 RTGenericyruzds4w7 10 mg · Tablet 48 in stock" [ref=e473] [cursor=pointer]:
              - generic [ref=e474]: RT Batchmed yruzds4w7
              - generic [ref=e475]: "200.00"
              - generic [ref=e476]: RTGenericyruzds4w7 10 mg · Tablet
              - generic [ref=e477]: 48 in stock
            - button "RT Batchmed zic8gcazy 200.00 RTGenericzic8gcazy 10 mg · Tablet Exp 16 Jan 2027 55 in stock" [ref=e478] [cursor=pointer]:
              - generic [ref=e479]: RT Batchmed zic8gcazy
              - generic [ref=e480]: "200.00"
              - generic [ref=e481]: RTGenericzic8gcazy 10 mg · Tablet
              - generic [ref=e482]: Exp 16 Jan 2027
              - generic [ref=e483]: 55 in stock
            - button "RT Batchmed zliomtu9i 200.00 RTGenericzliomtu9i 10 mg · Tablet Exp 16 Jan 2027 55 in stock" [ref=e484] [cursor=pointer]:
              - generic [ref=e485]: RT Batchmed zliomtu9i
              - generic [ref=e486]: "200.00"
              - generic [ref=e487]: RTGenericzliomtu9i 10 mg · Tablet
              - generic [ref=e488]: Exp 16 Jan 2027
              - generic [ref=e489]: 55 in stock
            - button "RT Paracetamol w88kg81 100.00 RTGenericw88kg81 10 mg · Tablet  Out of stock" [ref=e490] [cursor=pointer]:
              - generic [ref=e491]: RT Paracetamol w88kg81
              - generic [ref=e492]: "100.00"
              - generic [ref=e493]: RTGenericw88kg81 10 mg · Tablet
              - generic [ref=e494]:
                - generic [ref=e495]: 
                - text: Out of stock
            - button "RT Paracetamol x2gdm98 100.00 RTGenericx2gdm98 10 mg · Tablet Exp 16 Jan 2027 400 in stock" [ref=e496] [cursor=pointer]:
              - generic [ref=e497]: RT Paracetamol x2gdm98
              - generic [ref=e498]: "100.00"
              - generic [ref=e499]: RTGenericx2gdm98 10 mg · Tablet
              - generic [ref=e500]: Exp 16 Jan 2027
              - generic [ref=e501]: 400 in stock
            - button "RT Paracetamol x6bjreogf 100.00 RTGenericx6bjreogf 10 mg · Tablet Exp 16 Jan 2027 398 in stock" [ref=e502] [cursor=pointer]:
              - generic [ref=e503]: RT Paracetamol x6bjreogf
              - generic [ref=e504]: "100.00"
              - generic [ref=e505]: RTGenericx6bjreogf 10 mg · Tablet
              - generic [ref=e506]: Exp 16 Jan 2027
              - generic [ref=e507]: 398 in stock
            - button "RT Paracetamol xivy72mw8 100.00 RTGenericxivy72mw8 10 mg · Tablet Exp 16 Jan 2027 3,967 in stock" [ref=e508] [cursor=pointer]:
              - generic [ref=e509]: RT Paracetamol xivy72mw8
              - generic [ref=e510]: "100.00"
              - generic [ref=e511]: RTGenericxivy72mw8 10 mg · Tablet
              - generic [ref=e512]: Exp 16 Jan 2027
              - generic [ref=e513]: 3,967 in stock
            - button "RT Probe w3gas4 100.00 RTGenericw3gas4 10 mg · Tablet Exp 16 Jan 2027 27 in stock" [ref=e514] [cursor=pointer]:
              - generic [ref=e515]: RT Probe w3gas4
              - generic [ref=e516]: "100.00"
              - generic [ref=e517]: RTGenericw3gas4 10 mg · Tablet
              - generic [ref=e518]: Exp 16 Jan 2027
              - generic [ref=e519]: 27 in stock
            - button "RT Swapmed x2o2y16 250.00 RTGenericx2o2y16 10 mg · Tablet 100 in stock" [ref=e520] [cursor=pointer]:
              - generic [ref=e521]: RT Swapmed x2o2y16
              - generic [ref=e522]: "250.00"
              - generic [ref=e523]: RTGenericx2o2y16 10 mg · Tablet
              - generic [ref=e524]: 100 in stock
            - button "RT Swapmed x6swrdk09 250.00 RTGenericx6swrdk09 10 mg · Tablet 100 in stock" [ref=e525] [cursor=pointer]:
              - generic [ref=e526]: RT Swapmed x6swrdk09
              - generic [ref=e527]: "250.00"
              - generic [ref=e528]: RTGenericx6swrdk09 10 mg · Tablet
              - generic [ref=e529]: 100 in stock
            - button "RT Swapmed xjcibfbaz 250.00 RTGenericxjcibfbaz 10 mg · Tablet 998 in stock" [ref=e530] [cursor=pointer]:
              - generic [ref=e531]: RT Swapmed xjcibfbaz
              - generic [ref=e532]: "250.00"
              - generic [ref=e533]: RTGenericxjcibfbaz 10 mg · Tablet
              - generic [ref=e534]: 998 in stock
            - button "RT UiMed 0mfyy1f28 100.00 RTGeneric0mfyy1f28 10 mg · Tablet Exp 16 Jan 2027 2,461 in stock" [ref=e535] [cursor=pointer]:
              - generic [ref=e536]: RT UiMed 0mfyy1f28
              - generic [ref=e537]: "100.00"
              - generic [ref=e538]: RTGeneric0mfyy1f28 10 mg · Tablet
              - generic [ref=e539]: Exp 16 Jan 2027
              - generic [ref=e540]: 2,461 in stock
            - button "RT UiSwap 0n70tcyjy 250.00 RTGeneric0n70tcyjy 10 mg · Tablet 998 in stock" [ref=e541] [cursor=pointer]:
              - generic [ref=e542]: RT UiSwap 0n70tcyjy
              - generic [ref=e543]: "250.00"
              - generic [ref=e544]: RTGeneric0n70tcyjy 10 mg · Tablet
              - generic [ref=e545]: 998 in stock
            - button "SC Deactivate Me 20.00 Scdeact 1 mg · Tablet 10 in stock" [ref=e546] [cursor=pointer]:
              - generic [ref=e547]: SC Deactivate Me
              - generic [ref=e548]: "20.00"
              - generic [ref=e549]: Scdeact 1 mg · Tablet
              - generic [ref=e550]: 10 in stock
            - button "SC Expired Only 25.00 Scexp 7 mg · Tablet  Expired" [ref=e551] [cursor=pointer]:
              - generic [ref=e552]: SC Expired Only
              - generic [ref=e553]: "25.00"
              - generic [ref=e554]: Scexp 7 mg · Tablet
              - generic [ref=e555]:
                - generic [ref=e556]: 
                - text: Expired
            - button "SC Expires Today 20.00 Sctoday 9 mg · Tablet Exp 18 Dec 2026 5 in stock" [ref=e557] [cursor=pointer]:
              - generic [ref=e558]: SC Expires Today
              - generic [ref=e559]: "20.00"
              - generic [ref=e560]: Sctoday 9 mg · Tablet
              - generic [ref=e561]: Exp 18 Dec 2026
              - generic [ref=e562]: 5 in stock
            - button "SC Fivepack 100.00 Scfive 5 mg · Tablet 5 in stock" [ref=e563] [cursor=pointer]:
              - generic [ref=e564]: SC Fivepack
              - generic [ref=e565]: "100.00"
              - generic [ref=e566]: Scfive 5 mg · Tablet
              - generic [ref=e567]: 5 in stock
            - button "SC Lastone 100.00 Sclast 1 mg · Tablet  Out of stock" [ref=e568] [cursor=pointer]:
              - generic [ref=e569]: SC Lastone
              - generic [ref=e570]: "100.00"
              - generic [ref=e571]: Sclast 1 mg · Tablet
              - generic [ref=e572]:
                - generic [ref=e573]: 
                - text: Out of stock
            - button "SC Never Received 55.00 Scnever 8 mg · Syrup  Out of stock" [ref=e574] [cursor=pointer]:
              - generic [ref=e575]: SC Never Received
              - generic [ref=e576]: "55.00"
              - generic [ref=e577]: Scnever 8 mg · Syrup
              - generic [ref=e578]:
                - generic [ref=e579]: 
                - text: Out of stock
            - button "SC Offline Five 40.00 Scofive 9 mg · Tablet 1 in stock" [ref=e580] [cursor=pointer]:
              - generic [ref=e581]: SC Offline Five
              - generic [ref=e582]: "40.00"
              - generic [ref=e583]: Scofive 9 mg · Tablet
              - generic [ref=e584]: 1 in stock
            - button "SC Offline Mix 40.00 Scoff 9 mg · Tablet Exp 17 Jan 2027 70 in stock" [ref=e585] [cursor=pointer]:
              - generic [ref=e586]: SC Offline Mix
              - generic [ref=e587]: "40.00"
              - generic [ref=e588]: Scoff 9 mg · Tablet
              - generic [ref=e589]: Exp 17 Jan 2027
              - generic [ref=e590]: 70 in stock
            - button "SC Plain Gadget 75.00 20 in stock" [ref=e591] [cursor=pointer]:
              - generic [ref=e592]: SC Plain Gadget
              - generic [ref=e593]: "75.00"
              - generic [ref=e594]: 20 in stock
            - button "SC Pricey 100.00 Scprice 4 mg · Tablet 49 in stock" [ref=e595] [cursor=pointer]:
              - generic [ref=e596]: SC Pricey
              - generic [ref=e597]: "100.00"
              - generic [ref=e598]: Scprice 4 mg · Tablet
              - generic [ref=e599]: 49 in stock
            - button "SC Recheck 60.00 Screchk 2 mg · Tablet 28 in stock" [ref=e600] [cursor=pointer]:
              - generic [ref=e601]: SC Recheck
              - generic [ref=e602]: "60.00"
              - generic [ref=e603]: Screchk 2 mg · Tablet
              - generic [ref=e604]: 28 in stock
            - button "SC Replay 80.00 Screplay 6 mg · Tablet  Out of stock" [ref=e605] [cursor=pointer]:
              - generic [ref=e606]: SC Replay
              - generic [ref=e607]: "80.00"
              - generic [ref=e608]: Screplay 6 mg · Tablet
              - generic [ref=e609]:
                - generic [ref=e610]: 
                - text: Out of stock
            - button "SC Totals Item 33.33 Sctot 3 mg · Tablet 187 in stock" [ref=e611] [cursor=pointer]:
              - generic [ref=e612]: SC Totals Item
              - generic [ref=e613]: "33.33"
              - generic [ref=e614]: Sctot 3 mg · Tablet
              - generic [ref=e615]: 187 in stock
            - button "SC Uniqum 10 mg 90.00 Scuniq 10 mg · Capsule 20 in stock" [ref=e616] [cursor=pointer]:
              - generic [ref=e617]: SC Uniqum 10 mg
              - generic [ref=e618]: "90.00"
              - generic [ref=e619]: Scuniq 10 mg · Capsule
              - generic [ref=e620]: 20 in stock
            - button "SC Zedol 500 mg Tablet 50.00 Scedol 500 mg · Tablet Exp 17 Jan 2027 80 in stock" [ref=e621] [cursor=pointer]:
              - generic [ref=e622]: SC Zedol 500 mg Tablet
              - generic [ref=e623]: "50.00"
              - generic [ref=e624]: Scedol 500 mg · Tablet
              - generic [ref=e625]: Exp 17 Jan 2027
              - generic [ref=e626]: 80 in stock
            - button "SC Zedol 650 mg Tablet 70.00 Scedol 650 mg · Tablet 10 in stock" [ref=e627] [cursor=pointer]:
              - generic [ref=e628]: SC Zedol 650 mg Tablet
              - generic [ref=e629]: "70.00"
              - generic [ref=e630]: Scedol 650 mg · Tablet
              - generic [ref=e631]: 10 in stock
            - button "SC Zedol Eco 500 30.00 Scedol 500 mg · Tablet 30 in stock" [ref=e632] [cursor=pointer]:
              - generic [ref=e633]: SC Zedol Eco 500
              - generic [ref=e634]: "30.00"
              - generic [ref=e635]: Scedol 500 mg · Tablet
              - generic [ref=e636]: 30 in stock
            - button "SC Zedol Gen 500 35.00 Scedol 500 mg · Tablet  Out of stock" [ref=e637] [cursor=pointer]:
              - generic [ref=e638]: SC Zedol Gen 500
              - generic [ref=e639]: "35.00"
              - generic [ref=e640]: Scedol 500 mg · Tablet
              - generic [ref=e641]:
                - generic [ref=e642]: 
                - text: Out of stock
            - button "SC Zedol Plus 500 45.00 Scedol 500 mg · Tablet 30 in stock" [ref=e643] [cursor=pointer]:
              - generic [ref=e644]: SC Zedol Plus 500
              - generic [ref=e645]: "45.00"
              - generic [ref=e646]: Scedol 500 mg · Tablet
              - generic [ref=e647]: 30 in stock
            - button "SE Amoxil 500 Capsule 100.00 SE Amoxicillin 500 mg · Capsule 99 in stock" [ref=e648] [cursor=pointer]:
              - generic [ref=e649]: SE Amoxil 500 Capsule
              - generic [ref=e650]: "100.00"
              - generic [ref=e651]: SE Amoxicillin 500 mg · Capsule
              - generic [ref=e652]: 99 in stock
            - button "SE Brand-A Para 500 60.00 SE Paracetamol 500 mg · Tablet  Out of stock" [ref=e653] [cursor=pointer]:
              - generic [ref=e654]: SE Brand-A Para 500
              - generic [ref=e655]: "60.00"
              - generic [ref=e656]: SE Paracetamol 500 mg · Tablet
              - generic [ref=e657]:
                - generic [ref=e658]: 
                - text: Out of stock
            - button "SE Cetrizine 10 mg 30.00 SE Cetirizine 10 mg · Tablet 97 in stock" [ref=e659] [cursor=pointer]:
              - generic [ref=e660]: SE Cetrizine 10 mg
              - generic [ref=e661]: "30.00"
              - generic [ref=e662]: SE Cetirizine 10 mg · Tablet
              - generic [ref=e663]: 97 in stock
            - button "SE Deliverex 100 150.00 SE Deliveramide 100 mg · Tablet Exp 15 Feb 2027 50 in stock" [ref=e664] [cursor=pointer]:
              - generic [ref=e665]: SE Deliverex 100
              - generic [ref=e666]: "150.00"
              - generic [ref=e667]: SE Deliveramide 100 mg · Tablet
              - generic [ref=e668]: Exp 15 Feb 2027
              - generic [ref=e669]: 50 in stock
            - button "SE Deliverex 23986 150.00 SE Deliveramide 200 mg · Tablet 25 in stock" [ref=e670] [cursor=pointer]:
              - generic [ref=e671]: SE Deliverex 23986
              - generic [ref=e672]: "150.00"
              - generic [ref=e673]: SE Deliveramide 200 mg · Tablet
              - generic [ref=e674]: 25 in stock
            - button "SE Deliverex 81247 150.00 SE Deliveramide 200 mg · Tablet  Out of stock" [ref=e675] [cursor=pointer]:
              - generic [ref=e676]: SE Deliverex 81247
              - generic [ref=e677]: "150.00"
              - generic [ref=e678]: SE Deliveramide 200 mg · Tablet
              - generic [ref=e679]:
                - generic [ref=e680]: 
                - text: Out of stock
            - button "SE Deliverex 98106 150.00 SE Deliveramide 200 mg · Tablet  Out of stock" [ref=e681] [cursor=pointer]:
              - generic [ref=e682]: SE Deliverex 98106
              - generic [ref=e683]: "150.00"
              - generic [ref=e684]: SE Deliveramide 200 mg · Tablet
              - generic [ref=e685]:
                - generic [ref=e686]: 
                - text: Out of stock
            - button "SE Deliverex 99249 150.00 SE Deliveramide 200 mg · Tablet Exp 16 Feb 2027 50 in stock" [ref=e687] [cursor=pointer]:
              - generic [ref=e688]: SE Deliverex 99249
              - generic [ref=e689]: "150.00"
              - generic [ref=e690]: SE Deliveramide 200 mg · Tablet
              - generic [ref=e691]: Exp 16 Feb 2027
              - generic [ref=e692]: 50 in stock
            - button "SE Gen-B Para 500 45.00 SE Paracetamol 500 mg · Tablet 30 in stock" [ref=e693] [cursor=pointer]:
              - generic [ref=e694]: SE Gen-B Para 500
              - generic [ref=e695]: "45.00"
              - generic [ref=e696]: SE Paracetamol 500 mg · Tablet
              - generic [ref=e697]: 30 in stock
            - button "SE Gen-C Para 500 40.00 SE Paracetamol 500 mg · Tablet 29 in stock" [ref=e698] [cursor=pointer]:
              - generic [ref=e699]: SE Gen-C Para 500
              - generic [ref=e700]: "40.00"
              - generic [ref=e701]: SE Paracetamol 500 mg · Tablet
              - generic [ref=e702]: 29 in stock
            - button "SE Monthend 5 mg 70.00 SE Monthendol 5 mg · Tablet 20 in stock" [ref=e703] [cursor=pointer]:
              - generic [ref=e704]: SE Monthend 5 mg
              - generic [ref=e705]: "70.00"
              - generic [ref=e706]: SE Monthendol 5 mg · Tablet
              - generic [ref=e707]: 20 in stock
            - button "SE Offsyrup 100 ml 120.00 SE Offsyrupine 100 mg/5 ml · Syrup 25 in stock" [ref=e708] [cursor=pointer]:
              - generic [ref=e709]: SE Offsyrup 100 ml
              - generic [ref=e710]: "120.00"
              - generic [ref=e711]: SE Offsyrupine 100 mg/5 ml · Syrup
              - generic [ref=e712]: 25 in stock
            - button "SE Toothpaste 200.00 50 in stock" [ref=e713] [cursor=pointer]:
              - generic [ref=e714]: SE Toothpaste
              - generic [ref=e715]: "200.00"
              - generic [ref=e716]: 50 in stock
            - button "SE Trapmed 250 90.00 SE Trapmedicine 250 mg · Tablet  Expired" [ref=e717] [cursor=pointer]:
              - generic [ref=e718]: SE Trapmed 250
              - generic [ref=e719]: "90.00"
              - generic [ref=e720]: SE Trapmedicine 250 mg · Tablet
              - generic [ref=e721]:
                - generic [ref=e722]: 
                - text: Expired
            - button "Serenace Ampoules (The Searle Company Limited) [6's] 89.18 haloperidol 5 MG/ML · Injection  Out of stock" [ref=e723] [cursor=pointer]:
              - generic [ref=e724]: Serenace Ampoules (The Searle Company Limited) [6's]
              - generic [ref=e725]: "89.18"
              - generic [ref=e726]: haloperidol 5 MG/ML · Injection
              - generic [ref=e727]:
                - generic [ref=e728]: 
                - text: Out of stock
            - button "Toothbrush 150.00 25 in stock" [ref=e729] [cursor=pointer]:
              - generic [ref=e730]: Toothbrush
              - generic [ref=e731]: "150.00"
              - generic [ref=e732]: 25 in stock
            - button "Ventolin Inhaler 600.00 Albuterol / Salbutamol 100 mcg · Inhaler 12 in stock" [ref=e733] [cursor=pointer]:
              - generic [ref=e734]: Ventolin Inhaler
              - generic [ref=e735]: "600.00"
              - generic [ref=e736]: Albuterol / Salbutamol 100 mcg · Inhaler
              - generic [ref=e737]: 12 in stock
      - complementary "Cart" [ref=e738]:
        - button " Walk-in customer" [ref=e740] [cursor=pointer]:
          - generic [ref=e741]: 
          - generic [ref=e742]: Walk-in customer
        - generic [ref=e744]:
          - generic [ref=e745]: 
          - text: Tap a product or scan a barcode.
        - generic [ref=e746]:
          - generic [ref=e747]: Subtotal
          - generic [ref=e748]: "0.00"
          - generic [ref=e749]: Tax 18%
          - generic [ref=e750]: "0.00"
          - generic [ref=e751]: Total
          - generic [ref=e752]: PKR 0.00
        - generic [ref=e753]:
          - button " Discount" [disabled] [ref=e754]:
            - generic [ref=e755]: 
            - text: Discount
          - button " Note" [ref=e756] [cursor=pointer]:
            - generic [ref=e757]: 
            - text: Note
        - generic [ref=e758]:
          - button " Cash exact" [disabled] [ref=e759]:
            - generic [ref=e760]: 
            - text: Cash exact
          - button " Card" [disabled] [ref=e761]:
            - generic [ref=e762]: 
            - text: Card
        - button "PAY PKR 0.00" [disabled] [ref=e763]
      - text:    
```

# Test source

```ts
  1   | import { Page } from '@playwright/test';
  2   | import { readFileSync } from 'node:fs';
  3   | import { resolve } from 'node:path';
  4   | import { call as rawCall, login as rawLogin } from '../api';
  5   | 
  6   | /** The shared API drops/times out requests under load: retry network-level failures (never a normal HTTP answer). */
  7   | export async function call(method: string, path: string, body?: unknown, token?: string) {
  8   |     let last: unknown;
  9   |     for (let i = 0; i < 5; i++) {
  10  |         try { return await rawCall(method, path, body, token); } catch (e) { last = e; await new Promise(r => setTimeout(r, 5000 * (i + 1))); }
  11  |     }
  12  |     throw last;
  13  | }
  14  | async function login(email: string, password: string): Promise<string> {
  15  |     for (let i = 0; i < 5; i++) {
  16  |         try { return await rawLogin(email, password); } catch (e) { if (i === 4) throw e; await new Promise(r => setTimeout(r, 5000 * (i + 1))); }
  17  |     }
  18  |     throw new Error('unreachable');
  19  | }
  20  | import { TERMINAL, enterPin, seed } from '../till';
  21  | 
  22  | export interface ScProduct { id: number; name: string; sku: string; productUuid: string; variantId: number; variantUuid: string; barcode: string; price: number }
  23  | export const SC: Record<string, ScProduct> = JSON.parse(readFileSync(resolve(__dirname, 'sc-seed.json'), 'utf8')).products;
  24  | export const s = seed();
  25  | export const terminalUuid: string = (s.terminals ?? { T1: s.terminal.uuid })[TERMINAL];
  26  | export const warehouseUuid: string = s.warehouse.uuid;
  27  | 
  28  | let adminCache: { t: string; at: number } | null = null;
  29  | export async function adminToken(): Promise<string> {
  30  |     if (!adminCache || Date.now() - adminCache.at > 8 * 60_000) adminCache = { t: await login('admin@e2epharmacy.test', 'E2e@Pharma2026'), at: Date.now() };
  31  |     return adminCache.t;
  32  | }
  33  | const pinCache = new Map<string, { t: string; at: number }>();
  34  | export async function tillToken(pin = '4321'): Promise<string> {
  35  |     const c = pinCache.get(pin);
  36  |     if (c && Date.now() - c.at < 8 * 60_000) return c.t;
  37  |     const r = await call('POST', 'pos/auth/pin', { terminalUuid, pin }, await adminToken());
  38  |     if (r.status !== 200) throw new Error(`pin sign-in ${r.status} ${JSON.stringify(r.body).slice(0, 200)}`);
  39  |     pinCache.set(pin, { t: r.body.result.accessToken, at: Date.now() });
  40  |     return r.body.result.accessToken;
  41  | }
  42  | export async function currentShift(tok: string): Promise<any> {
  43  |     const r = await call('GET', `pos/terminals/${terminalUuid}/shifts/current`, undefined, tok);
  44  |     return r.body?.result ?? null;
  45  | }
  46  | /** Batch -> quantity of an SC product, straight from the back office. */
  47  | export async function batchQty(key: string): Promise<Record<string, number>> {
  48  |     const t = await adminToken();
  49  |     const r = await call('GET', `pharmacy/batches?productUuid=${SC[key].productUuid}&warehouseUuid=${warehouseUuid}`, undefined, t);
  50  |     const out: Record<string, number> = {};
  51  |     for (const b of r.body.result?.batches ?? []) out[b.batchNumber] = b.quantity;
  52  |     // a batch that is used up disappears from the list: read it as 0
  53  |     return new Proxy(out, { get: (t, k) => (typeof k === 'string' ? (t[k] ?? 0) : undefined) });
  54  | }
  55  | /** Sends an order straight to the server, the way an offline/stale till would. Exclusive 18% tax on the lines. */
  56  | export async function replayOrder(lines: { key: string; qty: number; price?: number }[], opts: { offline?: boolean } = {}) {
  57  |     const tok = await tillToken('4321');
  58  |     const shift = await currentShift(tok);
> 59  |     const subtotal = lines.reduce((a, l) => a + (l.price ?? SC[l.key].price) * l.qty, 0);
      |                                                                       ^ TypeError: Cannot read properties of undefined (reading 'price')
  60  |     const total = Math.round(subtotal * 1.18 * 100) / 100;
  61  |     const localId = `sc-replay-${Date.now()}-${Math.random().toString(16).slice(2, 8)}`;
  62  |     const body = {
  63  |         localId, terminalUuid, shiftUuid: shift.uuid, sessionUuid: null, sessionLocalId: null, offlineNumber: null,
  64  |         createdAtLocal: new Date().toISOString(), isOffline: !!opts.offline, customerUuid: null,
  65  |         lines: lines.map((l, i) => ({ localLineId: `${localId}-${i}`, variantUuid: SC[l.key].variantUuid, quantity: l.qty, unitPrice: l.price ?? SC[l.key].price, discountType: 'NONE', discountValue: 0, barcode: null, note: null })),
  66  |         orderDiscountType: 'NONE', orderDiscountValue: 0, note: null,
  67  |         payments: [{ localId: `${localId}-p`, method: 'CASH', amount: total, changeGiven: 0, reference: null }],
  68  |         offlineCredit: false, clientTotals: { subtotal, discountAmount: 0, taxTotal: Math.round(subtotal * 0.18 * 100) / 100, grandTotal: total }
  69  |     };
  70  |     const r = await call('POST', 'pos/orders/sync', body, tok);
  71  |     return { status: r.status, body: r.body, localId, tok };
  72  | }
  73  | export async function orderOf(tok: string, uuid: string) {
  74  |     return (await call('GET', `pos/orders/${uuid}`, undefined, tok)).body.result;
  75  | }
  76  | 
  77  | // ── till helpers ────────────────────────────────────────────────────────────
  78  | export const tile = (page: Page, k: string) => page.getByTestId(`pos-tile-${SC[k]?.sku ?? s.products[k].sku}`);
  79  | export const line = (page: Page, k: string) => page.getByTestId(`pos-line-${SC[k]?.sku ?? s.products[k].sku}`);
  80  | export const qtyBtn = (page: Page, k: string) => line(page, k).getByRole('button', { name: 'Quantity' });
  81  | export const nameOf = (k: string) => SC[k]?.name ?? s.products[k].name;
  82  | export const toastText = (page: Page) => page.locator('.p-toast-message, .p-toast');
  83  | 
  84  | export async function find(page: Page, k: string) {
  85  |     await page.getByPlaceholder(/Search name, SKU/).fill(nameOf(k));
  86  |     return tile(page, k);
  87  | }
  88  | /** Search + tap. */
  89  | export async function tap(page: Page, k: string) {
  90  |     await (await find(page, k)).click();
  91  | }
  92  | export async function setQty(page: Page, k: string, n: number) {
  93  |     await qtyBtn(page, k).click();
  94  |     await page.locator('p-dialog input[type=number]').fill(String(n));
  95  |     await page.getByRole('button', { name: 'OK' }).click();
  96  | }
  97  | export const cartIsEmpty = (page: Page) => expect(page.getByTestId('pos-cart')).toContainText('Tap a product');
  98  | 
  99  | /** Quick-cash the current cart and return the local id of the sale (from the receipt URL). Leaves the till on a fresh sell screen. */
  100 | export async function sellCashExact(page: Page): Promise<string> {
  101 |     await page.getByTestId('pos-quick-cash').click();
  102 |     await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 300_000 });
  103 |     const id = decodeURIComponent(page.url().split('/receipt/')[1].split(/[?#]/)[0]);
  104 |     await page.getByTestId('receipt-new').click();
  105 |     await expect(page.getByTestId('pos-sell')).toBeVisible();
  106 |     return id;
  107 | }
  108 | export async function serverOrderByLocal(localId: string, tries = 20) {
  109 |     const tok = await tillToken('4321');
  110 |     for (let i = 0; i < tries; i++) {
  111 |         const r = await call('GET', `pos/orders/by-local/${encodeURIComponent(localId)}`, undefined, tok);
  112 |         if (r.status === 200 && r.body.result) return { order: r.body.result, tok };
  113 |         await new Promise(res => setTimeout(res, 3000));
  114 |     }
  115 |     throw new Error('order never reached the server: ' + localId);
  116 | }
  117 | /** Settings -> Sync now (or Full sync) -> back to the till (the cart is kept: it lives in a service, not on the page). */
  118 | export async function syncTill(page: Page, full = false) {
  119 |     await page.getByRole('link', { name: 'Settings' }).click();
  120 |     const btn = page.getByTestId(full ? 'settings-full-sync' : 'settings-sync');
  121 |     await btn.click();
  122 |     await page.waitForTimeout(1500);
  123 |     await expect(btn).toBeEnabled({ timeout: 120_000 });
  124 |     await page.getByRole('link', { name: 'Sell' }).click();
  125 |     await expect(page.getByTestId('pos-sell')).toBeVisible();
  126 | }
  127 | export async function reSignIn(page: Page, who: 'admin' | 'cashier') {
  128 |     await enterPin(page, s.users[who].pin);
  129 | }
  130 | 
  131 | // ── own till fixture ────────────────────────────────────────────────────────
  132 | // till.ts picks the terminal button with /\bT2\b/, but the button's accessible name is "Till 2T2 · E2E Pharmacy Use"
  133 | // (no space between "2" and "T2"), so there is no word boundary and the pick times out for every terminal but none matched.
  134 | import { test as base, expect as baseExpect } from '@playwright/test';
  135 | async function prepareDeviceSc(page: Page): Promise<void> {
  136 |     await page.goto('/pos');
  137 |     const device = page.getByTestId('pos-device-login');
  138 |     const pin = page.getByTestId('pos-pin');
  139 |     const picker = page.getByTestId('pos-terminal-picker');
  140 |     await expect(device.or(pin).or(picker)).toBeVisible({ timeout: 200_000 });
  141 |     if (await device.isVisible()) {
  142 |         await page.locator('#pos-email').fill('admin@e2epharmacy.test');
  143 |         await page.locator('#pos-pw').fill('E2e@Pharma2026');
  144 |         await page.getByRole('button', { name: 'Sign in' }).click();
  145 |         await expect(picker.or(pin)).toBeVisible({ timeout: 200_000 });
  146 |     }
  147 |     if (await picker.isVisible()) {
  148 |         await picker.getByRole('button', { name: new RegExp(`${TERMINAL} ·`) }).first().click();
  149 |         await expect(pin).toBeVisible({ timeout: 60_000 });
  150 |     }
  151 | }
  152 | export const test = base.extend<{}, { shared: Page }>({
  153 |     shared: [
  154 |         async ({ browser }, use) => {
  155 |             const token = await adminToken();
  156 |             await call('POST', `pos/terminals/${terminalUuid}/unbind`, {}, token);
  157 |             const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } });
  158 |             const page = await ctx.newPage();
  159 |             for (let attempt = 1; ; attempt++) {
```
# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: discounts\discount-approval.spec.ts >> DX-01 cashier discount needs a supervisor PIN: no PIN is refused
- Location: tests\discounts\discount-approval.spec.ts:12:1

# Error details

```
Test timeout of 900000ms exceeded.
```

# Page snapshot

```yaml
- generic [ref=e1]:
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
        - generic [ref=e14]: 
        - text: Offline sign-in
      - generic [ref=e15]:
        - generic [ref=e16]: 
        - text: E2E Cashier
      - navigation [ref=e17]:
        - link "Sell" [ref=e18] [cursor=pointer]:
          - /url: pos/sell
          - generic [ref=e19]: 
        - link "Shift" [ref=e21] [cursor=pointer]:
          - /url: pos/shift
          - generic [ref=e22]: 
        - link "History" [ref=e24] [cursor=pointer]:
          - /url: pos/history
          - generic [ref=e25]: 
        - link "Settings" [ref=e27] [cursor=pointer]:
          - /url: pos/settings
          - generic [ref=e28]: 
        - button "Lock" [ref=e29] [cursor=pointer]:
          - generic [ref=e30]: 
    - main [ref=e32]:
      - generic [ref=e34]:
        - region "Products" [ref=e35]:
          - generic [ref=e36]:
            - generic [ref=e38]:
              - textbox "Search products" [ref=e39]:
                - /placeholder: Search name, SKU or scan a barcode  (F2)
                - text: Augmentin 625 mg
              - button "Clear search" [ref=e40] [cursor=pointer]:
                - generic [ref=e41]: 
            - tablist [ref=e42]:
              - tab " Favourites" [ref=e43] [cursor=pointer]:
                - generic [ref=e44]: 
                - text: Favourites
              - tab "All" [ref=e45] [cursor=pointer]
              - tab "Finished Goods" [ref=e46] [cursor=pointer]
              - tab "Medicine" [ref=e47] [cursor=pointer]
            - button "Augmentin 625 mg 450.00 Amoxicillin + Clavulanic acid 500 mg + 125 mg · Tablet 40 in stock" [active] [ref=e49] [cursor=pointer]:
              - generic [ref=e50]: Augmentin 625 mg
              - generic [ref=e51]: "450.00"
              - generic [ref=e52]: Amoxicillin + Clavulanic acid 500 mg + 125 mg · Tablet
              - generic [ref=e53]: 40 in stock
        - complementary "Cart" [ref=e54]:
          - generic [ref=e55]:
            - button " Walk-in customer" [ref=e56] [cursor=pointer]:
              - generic [ref=e57]: 
              - generic [ref=e58]: Walk-in customer
            - button "Clear order" [ref=e59] [cursor=pointer]:
              - generic [ref=e60]: 
          - generic [ref=e62]:
            - generic [ref=e63]:
              - generic [ref=e64]: Augmentin 625 mg
              - generic [ref=e65]: "531.00"
            - generic [ref=e66]: 1 × 450.00
            - generic [ref=e67]:
              - button "Less" [ref=e68] [cursor=pointer]:
                - generic [ref=e69]: 
              - button "Quantity" [ref=e70] [cursor=pointer]: "1"
              - button "More" [ref=e71] [cursor=pointer]:
                - generic [ref=e72]: 
              - button "Remove" [ref=e73] [cursor=pointer]:
                - generic [ref=e74]: 
          - generic [ref=e75]:
            - generic [ref=e76]: Items
            - generic [ref=e77]: "1"
            - generic [ref=e78]: Subtotal
            - generic [ref=e79]: "450.00"
            - generic [ref=e80]: Tax 18%
            - generic [ref=e81]: "81.00"
            - generic [ref=e82]: Total
            - generic [ref=e83]: PKR 531.00
          - button " Note" [ref=e85] [cursor=pointer]:
            - generic [ref=e86]: 
            - text: Note
          - generic [ref=e87]:
            - button " Cash exact" [ref=e88] [cursor=pointer]:
              - generic [ref=e89]: 
              - text: Cash exact
            - button " Card" [ref=e90] [cursor=pointer]:
              - generic [ref=e91]: 
              - text: Card
          - button "PAY PKR 531.00" [ref=e92] [cursor=pointer]
        - text:    
  - generic [ref=e95]:
    - generic [ref=e96]: "NG5002: \"as\" expression is only allowed on the primary @if block"
    - generic [ref=e97]: src/app/pos/ui/pos-sell.component.html:154:64
    - generic [ref=e98]: Click outside, press Esc key, or fix the code to dismiss.
```
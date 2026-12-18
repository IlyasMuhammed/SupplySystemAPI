# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: shelf-cart\d-shelf.spec.ts >> D-10i mixed basket: only the out-of-stock line is refused, payment still works
- Location: tests\shelf-cart\d-shelf.spec.ts:232:1

# Error details

```
Test timeout of 900000ms exceeded.
```

# Page snapshot

```yaml
- generic [ref=e2]:
  - banner [ref=e4]:
    - generic [ref=e5]:
      - generic [ref=e6]: 
      - generic [ref=e7]:
        - generic [ref=e8]: E2E Pharmacy
        - generic [ref=e9]: Till 2
    - generic [ref=e10]: Shift open
    - generic [ref=e11]:
      - generic [ref=e12]: 
      - text: Online
    - generic [ref=e13]:
      - generic [ref=e14]: 
      - text: E2E Admin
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
          - generic [ref=e36]:
            - textbox "Search products" [ref=e37]:
              - /placeholder: Search name, SKU or scan a barcode  (F2)
              - text: Disprin 300 mg
            - button "Clear search" [ref=e38] [cursor=pointer]:
              - generic [ref=e39]: 
          - tablist [ref=e40]:
            - tab " Favourites" [ref=e41] [cursor=pointer]:
              - generic [ref=e42]: 
              - text: Favourites
            - tab "All" [ref=e43] [cursor=pointer]
            - tab "Finished Goods" [ref=e44] [cursor=pointer]
            - tab "Medicine" [ref=e45] [cursor=pointer]
          - button "Disprin 300 mg 20.00 Aspirin 300 mg · Tablet  Out of stock" [ref=e47] [cursor=pointer]:
            - generic [ref=e48]: Disprin 300 mg
            - generic [ref=e49]: "20.00"
            - generic [ref=e50]: Aspirin 300 mg · Tablet
            - generic [ref=e51]:
              - generic [ref=e52]: 
              - text: Out of stock
      - complementary "Cart" [ref=e53]:
        - button " Walk-in customer" [ref=e55] [cursor=pointer]:
          - generic [ref=e56]: 
          - generic [ref=e57]: Walk-in customer
        - generic [ref=e59]:
          - generic [ref=e60]: 
          - text: Tap a product or scan a barcode.
        - generic [ref=e61]:
          - generic [ref=e62]: Subtotal
          - generic [ref=e63]: "0.00"
          - generic [ref=e64]: Tax 18%
          - generic [ref=e65]: "0.00"
          - generic [ref=e66]: Total
          - generic [ref=e67]: PKR 0.00
        - generic [ref=e68]:
          - button " Discount" [disabled] [ref=e69]:
            - generic [ref=e70]: 
            - text: Discount
          - button " Note" [ref=e71] [cursor=pointer]:
            - generic [ref=e72]: 
            - text: Note
          - button " Return" [ref=e73] [cursor=pointer]:
            - generic [ref=e74]: 
            - text: Return
        - generic [ref=e75]:
          - button " Cash exact" [disabled] [ref=e76]:
            - generic [ref=e77]: 
            - text: Cash exact
          - button " Card" [disabled] [ref=e78]:
            - generic [ref=e79]: 
            - text: Card
        - button "PAY PKR 0.00" [disabled] [ref=e80]
      - text:    
```
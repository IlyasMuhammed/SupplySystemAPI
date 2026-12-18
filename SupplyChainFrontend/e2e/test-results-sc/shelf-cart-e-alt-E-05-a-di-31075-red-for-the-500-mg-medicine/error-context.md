# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: shelf-cart\e-alt.spec.ts >> E-05 a different strength (650 mg) is never offered for the 500 mg medicine
- Location: tests\shelf-cart\e-alt.spec.ts:24:1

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
    - generic [ref=e31]:
      - generic [ref=e32]:
        - region "Products" [ref=e33]:
          - generic [ref=e34]:
            - generic [ref=e36]:
              - textbox "Search products" [ref=e37]:
                - /placeholder: Search name, SKU or scan a barcode  (F2)
                - text: SC Zedol Gen 500
              - button "Clear search" [ref=e38] [cursor=pointer]:
                - generic [ref=e39]: 
            - tablist [ref=e40]:
              - tab " Favourites" [ref=e41] [cursor=pointer]:
                - generic [ref=e42]: 
                - text: Favourites
              - tab "All" [ref=e43] [cursor=pointer]
              - tab "Finished Goods" [ref=e44] [cursor=pointer]
              - tab "Medicine" [ref=e45] [cursor=pointer]
            - button "SC Zedol Gen 500 35.00 Scedol 500 mg · Tablet  Out of stock" [ref=e47] [cursor=pointer]:
              - generic [ref=e48]: SC Zedol Gen 500
              - generic [ref=e49]: "35.00"
              - generic [ref=e50]: Scedol 500 mg · Tablet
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
      - dialog "Alternatives" [ref=e82]:
        - generic [ref=e85]:
          - generic [ref=e86]: Alternatives
          - button [active] [ref=e89] [cursor=pointer]
        - generic [ref=e94]:
          - paragraph [ref=e95]: SC Zedol Gen 500 is out of stock.
          - paragraph [ref=e96]: Scedol 500 mg · Tablet — instead of SC Zedol Gen 500
          - generic [ref=e97]:
            - button "SC Zedol Eco 500 30 in stock 30.00" [ref=e98] [cursor=pointer]:
              - generic [ref=e99]:
                - strong [ref=e100]: SC Zedol Eco 500
                - generic [ref=e101]: 30 in stock
              - generic [ref=e102]: "30.00"
            - button "SC Zedol Plus 500 30 in stock 45.00" [ref=e103] [cursor=pointer]:
              - generic [ref=e104]:
                - strong [ref=e105]: SC Zedol Plus 500
                - generic [ref=e106]: 30 in stock
              - generic [ref=e107]: "45.00"
            - button "SC Zedol 500 mg Tablet 80 in stock · expires 16 Jan 2027 50.00" [ref=e108] [cursor=pointer]:
              - generic [ref=e109]:
                - strong [ref=e110]: SC Zedol 500 mg Tablet
                - generic [ref=e111]: 80 in stock · expires 16 Jan 2027
              - generic [ref=e112]: "50.00"
```
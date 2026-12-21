# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: discounts\discount-approval.spec.ts >> DX-04 approved discounted sale completes and the server records the approval
- Location: tests\discounts\discount-approval.spec.ts:36:1

# Error details

```
Test timeout of 900000ms exceeded.
```

# Page snapshot

```yaml
- main [ref=f1e3]:
  - generic [ref=f1e6]:
    - generic [ref=f1e7]:
      - generic [ref=f1e8]: 
      - text: SMS POS
      - generic [ref=f1e9]: Online
    - generic [ref=f1e10]:
      - generic [ref=f1e11]:
        - heading "Locked" [level=1] [ref=f1e12]
        - paragraph [ref=f1e13]: E2E Pharmacy · Till 1
        - paragraph [ref=f1e14]: E2E Cashier can resume with their PIN; another PIN switches cashier and clears the cart.
      - generic [ref=f1e16]:
        - generic "0 digits entered" [ref=f1e17]
        - generic [ref=f1e24]:
          - button "1" [ref=f1e25] [cursor=pointer]
          - button "2" [ref=f1e26] [cursor=pointer]
          - button "3" [ref=f1e27] [cursor=pointer]
          - button "4" [ref=f1e28] [cursor=pointer]
          - button "5" [ref=f1e29] [cursor=pointer]
          - button "6" [ref=f1e30] [cursor=pointer]
          - button "7" [ref=f1e31] [cursor=pointer]
          - button "8" [ref=f1e32] [cursor=pointer]
          - button "9" [ref=f1e33] [cursor=pointer]
          - button "Clear" [ref=f1e34] [cursor=pointer]:
            - generic [ref=f1e35]: 
          - button "0" [ref=f1e36] [cursor=pointer]
          - button "Backspace" [ref=f1e37] [cursor=pointer]:
            - generic [ref=f1e38]: 
        - button "Sign in" [disabled] [ref=f1e39]
```
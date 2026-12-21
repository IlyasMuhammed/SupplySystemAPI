# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: discounts\discount-approval.spec.ts >> DX-02 a wrong PIN and a cashier PIN are refused; the supervisor PIN approves
- Location: tests\discounts\discount-approval.spec.ts:19:1

# Error details

```
Test timeout of 900000ms exceeded.
```

# Page snapshot

```yaml
- main [ref=e3]:
  - generic [ref=e6]:
    - generic [ref=e7]:
      - generic [ref=e8]: 
      - text: SMS POS
      - generic [ref=e9]: Online
    - generic [ref=e10]:
      - heading "Choose this device's terminal" [level=1] [ref=e11]
      - paragraph [ref=e12]: This device is not bound yet. Signed in as E2E Admin.
      - generic [ref=e13]:
        - button "Till 1T1 · E2E Pharmacy Use" [ref=e14] [cursor=pointer]:
          - generic [ref=e15]:
            - strong [ref=e16]: Till 1
            - text: T1 · E2E Pharmacy
          - generic [ref=e17]: Use
        - button "Till 2T2 · E2E Pharmacy Bound to another device" [disabled] [ref=e18]:
          - generic [ref=e19]:
            - strong [ref=e20]: Till 2
            - text: T2 · E2E Pharmacy
          - generic [ref=e21]: Bound to another device
        - button "Till 3T3 · E2E Pharmacy Bound to another device" [disabled] [ref=e22]:
          - generic [ref=e23]:
            - strong [ref=e24]: Till 3
            - text: T3 · E2E Pharmacy
          - generic [ref=e25]: Bound to another device
        - button "Till 4T4 · E2E Pharmacy Bound to another device" [disabled] [ref=e26]:
          - generic [ref=e27]:
            - strong [ref=e28]: Till 4
            - text: T4 · E2E Pharmacy
          - generic [ref=e29]: Bound to another device
        - button "Till 5T5 · E2E Pharmacy Bound to another device" [disabled] [ref=e30]:
          - generic [ref=e31]:
            - strong [ref=e32]: Till 5
            - text: T5 · E2E Pharmacy
          - generic [ref=e33]: Bound to another device
        - button "Till 6T6 · E2E Pharmacy Bound to another device" [disabled] [ref=e34]:
          - generic [ref=e35]:
            - strong [ref=e36]: Till 6
            - text: T6 · E2E Pharmacy
          - generic [ref=e37]: Bound to another device
        - button "Till 7T7 · E2E Pharmacy Bound to another device" [disabled] [ref=e38]:
          - generic [ref=e39]:
            - strong [ref=e40]: Till 7
            - text: T7 · E2E Pharmacy
          - generic [ref=e41]: Bound to another device
        - button "Till 8T8 · E2E Pharmacy Bound to another device" [disabled] [ref=e42]:
          - generic [ref=e43]:
            - strong [ref=e44]: Till 8
            - text: T8 · E2E Pharmacy
          - generic [ref=e45]: Bound to another device
        - button "RT Branch TillRB1 · RT Branch Use" [ref=e46] [cursor=pointer]:
          - generic [ref=e47]:
            - strong [ref=e48]: RT Branch Till
            - text: RB1 · RT Branch
          - generic [ref=e49]: Use
      - generic [ref=e50]:
        - button "Refresh" [ref=e51] [cursor=pointer]
        - button "Sign out device" [ref=e52] [cursor=pointer]
```
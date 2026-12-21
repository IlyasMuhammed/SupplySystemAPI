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
- main [ref=f1e3]:
  - generic [ref=f1e6]:
    - generic [ref=f1e7]:
      - generic [ref=f1e8]: 
      - text: SMS POS
      - generic [ref=f1e9]: Online
    - generic [ref=f1e10]:
      - heading "Choose this device's terminal" [level=1] [ref=f1e11]
      - paragraph [ref=f1e12]: This device is not bound yet. Signed in as E2E Admin.
      - generic [ref=f1e13]:
        - button "Till 1T1 · E2E Pharmacy Bound to another device" [disabled] [ref=f1e14]:
          - generic [ref=f1e15]:
            - strong [ref=f1e16]: Till 1
            - text: T1 · E2E Pharmacy
          - generic [ref=f1e17]: Bound to another device
        - button "Till 2T2 · E2E Pharmacy Bound to another device" [disabled] [ref=f1e18]:
          - generic [ref=f1e19]:
            - strong [ref=f1e20]: Till 2
            - text: T2 · E2E Pharmacy
          - generic [ref=f1e21]: Bound to another device
        - button "Till 3T3 · E2E Pharmacy Bound to another device" [disabled] [ref=f1e22]:
          - generic [ref=f1e23]:
            - strong [ref=f1e24]: Till 3
            - text: T3 · E2E Pharmacy
          - generic [ref=f1e25]: Bound to another device
        - button "Till 4T4 · E2E Pharmacy Bound to another device" [disabled] [ref=f1e26]:
          - generic [ref=f1e27]:
            - strong [ref=f1e28]: Till 4
            - text: T4 · E2E Pharmacy
          - generic [ref=f1e29]: Bound to another device
        - button "Till 5T5 · E2E Pharmacy Bound to another device" [disabled] [ref=f1e30]:
          - generic [ref=f1e31]:
            - strong [ref=f1e32]: Till 5
            - text: T5 · E2E Pharmacy
          - generic [ref=f1e33]: Bound to another device
        - button "Till 6T6 · E2E Pharmacy Bound to another device" [disabled] [ref=f1e34]:
          - generic [ref=f1e35]:
            - strong [ref=f1e36]: Till 6
            - text: T6 · E2E Pharmacy
          - generic [ref=f1e37]: Bound to another device
        - button "Till 7T7 · E2E Pharmacy Bound to another device" [disabled] [ref=f1e38]:
          - generic [ref=f1e39]:
            - strong [ref=f1e40]: Till 7
            - text: T7 · E2E Pharmacy
          - generic [ref=f1e41]: Bound to another device
        - button "Till 8T8 · E2E Pharmacy Bound to another device" [disabled] [ref=f1e42]:
          - generic [ref=f1e43]:
            - strong [ref=f1e44]: Till 8
            - text: T8 · E2E Pharmacy
          - generic [ref=f1e45]: Bound to another device
        - button "RT Branch TillRB1 · RT Branch Use" [ref=f1e46] [cursor=pointer]:
          - generic [ref=f1e47]:
            - strong [ref=f1e48]: RT Branch Till
            - text: RB1 · RT Branch
          - generic [ref=f1e49]: Use
      - generic [ref=f1e50]:
        - button "Refresh" [ref=f1e51] [cursor=pointer]
        - button "Sign out device" [ref=f1e52] [cursor=pointer]
```
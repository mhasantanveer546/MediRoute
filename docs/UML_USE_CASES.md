# UML Use Cases

```mermaid
flowchart LR
    Guest([Guest / Reporter]) --> U1[Report emergency]
    Guest --> U2[Select map location]
    Customer([Customer]) --> U3[Search medicines]
    Customer --> U4[Place order]
    Customer --> U5[Track order]
    Rider([Rider]) --> U6[View assigned tour]
    Rider --> U7[Mark stop delivered / failed]
    Dispatcher([Dispatcher]) --> U8[View incident queue]
    Dispatcher --> U9[Advance emergency lifecycle]
    Dispatcher --> U10[Dispatch waiting orders]
    Admin([Admin]) --> U11[Manage medicine and stock]
    Admin --> U12[Block / reopen road]
    Admin --> U13[View dashboard and benchmarks]
    Admin --> U14[Search audit log]
```

## Actor permissions

- Guest: emergency reporting only; no account required for the emergency flow.
- Customer: medicine catalogue, order placement and own-order tracking.
- Rider: assigned delivery tour and stop status updates.
- Dispatcher: incident queue, emergency lifecycle and order dispatch.
- Admin: catalogue/stock, road state, dashboard, benchmarks and audit viewer.

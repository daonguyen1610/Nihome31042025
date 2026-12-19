# Flowcharts in specs

Every `specs/<NNN>-*/spec.md` shows its flows as Mermaid diagrams in a `## Sơ đồ luồng` section, placed after the delivery-status table of the module spec. GitHub renders them; add no tool or dependency.

- Draw each status lifecycle as `stateDiagram-v2`, and each multi-step or cross-role process (approval chain, gate, handoff) as `flowchart`. Keep a diagram to about 15 nodes; split it when it grows.
- Draw only delivered behavior, taken from the spec's FRs and scenarios or from the code. Never draw a transition, actor or rule that nobody confirmed. A `Target` or `Open decision` item goes in the text under the diagram, not in the diagram.
- Quote node labels that contain punctuation (`["..."]`). Use ASCII state ids with `state "Tên" as id` for Vietnamese names.
- A change that alters a status, transition, gate or approver updates the diagram in the same PR. Draw the flow in the module spec, never in a feature directory.

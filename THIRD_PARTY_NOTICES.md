# Third-party notices

UI-TARS Desktop action parsing and coordinate resizing
Copyright (c) 2025 Bytedance, Inc. and its affiliates.
Licensed under Apache License 2.0. See LICENSE-APACHE-2.0.txt.

The Python adaptation in runtime_yak.py uses the UI-TARS Desktop
action-parser 1.2.3 contract and V1.5 resize constants. It restricts actions
to Yak's guarded operations and maps scoped images into Yak window coordinates.

Sources

- https://github.com/bytedance/UI-TARS-desktop/blob/main/packages/ui-tars/action-parser/src/actionParser.ts
- https://github.com/bytedance/UI-TARS-desktop/blob/main/packages/ui-tars/shared/src/constants/vlm.ts
- https://github.com/bytedance/UI-TARS/blob/main/codes/ui_tars/prompt.py

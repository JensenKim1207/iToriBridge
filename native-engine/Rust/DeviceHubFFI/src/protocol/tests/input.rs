use super::*;

#[derive(Default)]
struct MockKeyboardStateSink {
    attempts: Vec<Vec<u8>>,
    fail_at: Option<usize>,
}

impl KeyboardStateSink for MockKeyboardStateSink {
    async fn replace(&mut self, pressed: BTreeSet<KeyboardUsage>) -> Result<(), HidError> {
        self.attempts
            .push(pressed.into_iter().map(KeyboardUsage::raw).collect());
        if self.fail_at == Some(self.attempts.len()) {
            Err(HidError::Device(IdeviceError::ServiceNotFound))
        } else {
            Ok(())
        }
    }
}

#[derive(Default)]
struct MockHardwareButtonSink {
    attempts: Vec<(HardwareButton, ButtonState)>,
    fail_at: Option<usize>,
}

impl HardwareButtonSink for MockHardwareButtonSink {
    async fn send(&mut self, button: HardwareButton, state: ButtonState) -> Result<(), HidError> {
        self.attempts.push((button, state));
        if self.fail_at == Some(self.attempts.len()) {
            Err(HidError::Device(IdeviceError::ServiceNotFound))
        } else {
            Ok(())
        }
    }
}

#[test]
fn hardware_button_taps_use_the_device_required_hold_duration() {
    assert_eq!(
        hardware_button_tap_hold(HardwareButton::Home),
        Duration::from_millis(50)
    );
    assert_eq!(
        hardware_button_tap_hold(HardwareButton::Lock),
        Duration::from_millis(300)
    );
    assert_eq!(
        hardware_button_tap_hold(HardwareButton::Siri),
        Duration::from_secs(1)
    );
    assert_eq!(
        hardware_button_tap_hold(HardwareButton::VolumeUp),
        Duration::from_millis(50)
    );
}

#[tokio::test]
async fn semantic_taps_emit_ordered_edges_and_retain_failed_releases_for_cleanup() {
    let mut keyboard_cleanup = InputCleanupState {
        pressed_keys: BTreeMap::from([(0x05, 0b0000_0010)]),
        ..Default::default()
    };
    let mut keyboard = MockKeyboardStateSink::default();
    handle_keyboard_intent_with_sink(
        KeyboardIntent::Tap {
            usage: 0x04,
            modifiers: 0b0000_0001,
        },
        &mut keyboard_cleanup,
        &mut keyboard,
    )
    .await
    .unwrap();
    assert_eq!(
        keyboard.attempts,
        vec![
            vec![0x05, 0xE0, 0xE1],       // Ctrl down (B + Shift already held stay)
            vec![0x04, 0x05, 0xE0, 0xE1], // A down with Ctrl
            vec![0x05, 0xE0, 0xE1],       // A up, Ctrl still held
            vec![0x05, 0xE1],             // Ctrl up
        ]
    );
    assert_eq!(
        keyboard_cleanup.pressed_keys,
        BTreeMap::from([(0x05, 0b0000_0010)])
    );

    let mut failed_keyboard_cleanup = InputCleanupState::default();
    let mut failed_keyboard = MockKeyboardStateSink {
        fail_at: Some(2),
        ..Default::default()
    };
    let failure = handle_keyboard_intent_with_sink(
        KeyboardIntent::Tap {
            usage: 0x04,
            modifiers: 0b1000_0001,
        },
        &mut failed_keyboard_cleanup,
        &mut failed_keyboard,
    )
    .await
    .unwrap_err();
    assert_eq!(failure.code, "input_delivery_failed");
    assert_eq!(
        failed_keyboard.attempts,
        vec![vec![0xE0, 0xE7], vec![0x04, 0xE0, 0xE7]]
    );
    assert_eq!(
        failed_keyboard_cleanup.pressed_keys,
        BTreeMap::from([(0x04, 0b1000_0001)])
    );

    let intent = crate::model::HardwareButtonIntent {
        button: DhHardwareButton::Home,
        phase: DhButtonPhase::Tap,
    };
    let mut button_cleanup = InputCleanupState::default();
    let mut button = MockHardwareButtonSink::default();
    handle_hardware_button_with_sink(intent, &mut button_cleanup, &mut button)
        .await
        .unwrap();
    assert_eq!(
        button.attempts,
        vec![
            (HardwareButton::Home, ButtonState::Down),
            (HardwareButton::Home, ButtonState::Up),
        ]
    );
    assert!(button_cleanup.pressed_buttons.is_empty());

    let mut failed_button_cleanup = InputCleanupState::default();
    let mut failed_button = MockHardwareButtonSink {
        fail_at: Some(2),
        ..Default::default()
    };
    let failure =
        handle_hardware_button_with_sink(intent, &mut failed_button_cleanup, &mut failed_button)
            .await
            .unwrap_err();
    assert_eq!(failure.code, "input_delivery_failed");
    assert_eq!(
        failed_button.attempts,
        vec![
            (HardwareButton::Home, ButtonState::Down),
            (HardwareButton::Home, ButtonState::Up),
        ]
    );
    assert_eq!(
        failed_button_cleanup.pressed_buttons,
        vec![HardwareButton::Home]
    );
}

#[derive(Default)]
struct MockReleaseSink {
    attempts: Vec<InputReleaseAction>,
    fail: Option<InputReleaseAction>,
}

impl InputReleaseSink for MockReleaseSink {
    async fn release(&mut self, action: InputReleaseAction) -> Result<(), HidError> {
        self.attempts.push(action);
        if self.fail == Some(action) {
            Err(HidError::Device(IdeviceError::ServiceNotFound))
        } else {
            Ok(())
        }
    }
}

#[test]
fn release_all_is_reverse_ordered_idempotent_and_continues_after_failure() {
    let runtime = tokio::runtime::Builder::new_current_thread()
        .enable_all()
        .build()
        .unwrap();
    runtime.block_on(async {
        let mut cleanup = InputCleanupState {
            touch_active: true,
            pressed_keys: BTreeMap::from([(0x04, 0), (0x05, 0b0000_0010)]),
            pressed_buttons: vec![HardwareButton::Home, HardwareButton::VolumeUp],
        };
        let mut sink = MockReleaseSink {
            fail: Some(InputReleaseAction::Keyboard),
            ..Default::default()
        };

        let failure = release_all_inputs_with_sink(&mut cleanup, &mut sink)
            .await
            .unwrap_err();
        assert_eq!(failure.stage, "input_cleanup");
        assert_eq!(
            sink.attempts,
            vec![
                InputReleaseAction::Touch,
                InputReleaseAction::Keyboard,
                InputReleaseAction::HardwareButton(HardwareButton::VolumeUp),
                InputReleaseAction::HardwareButton(HardwareButton::Home),
            ]
        );
        assert!(!cleanup.touch_active);
        assert_eq!(
            cleanup.pressed_keys,
            BTreeMap::from([(0x04, 0), (0x05, 0b0000_0010)])
        );
        assert!(cleanup.pressed_buttons.is_empty());

        let mut retry = MockReleaseSink::default();
        release_all_inputs_with_sink(&mut cleanup, &mut retry)
            .await
            .unwrap();
        assert_eq!(retry.attempts, vec![InputReleaseAction::Keyboard]);
        assert!(cleanup.release_plan().is_empty());

        let mut idempotent = MockReleaseSink::default();
        release_all_inputs_with_sink(&mut cleanup, &mut idempotent)
            .await
            .unwrap();
        assert!(idempotent.attempts.is_empty());
    });
}

#[tokio::test]
async fn modifier_taps_use_hardware_keyboard_order_and_plain_taps_do_not() {
    let mut cleanup = InputCleanupState::default();
    let mut keyboard = MockKeyboardStateSink::default();
    // Shift + T (ㅆ on the Korean layout)
    handle_keyboard_intent_with_sink(KeyboardIntent::Tap { usage: 0x17, modifiers: 0x02 }, &mut cleanup, &mut keyboard).await.unwrap();
    // Left Ctrl + Space (language switch)
    handle_keyboard_intent_with_sink(KeyboardIntent::Tap { usage: 0x2C, modifiers: 0x01 }, &mut cleanup, &mut keyboard).await.unwrap();
    // Left GUI (Command) + C
    handle_keyboard_intent_with_sink(KeyboardIntent::Tap { usage: 0x06, modifiers: 0x08 }, &mut cleanup, &mut keyboard).await.unwrap();
    // plain T
    handle_keyboard_intent_with_sink(KeyboardIntent::Tap { usage: 0x17, modifiers: 0x00 }, &mut cleanup, &mut keyboard).await.unwrap();
    assert_eq!(
        keyboard.attempts,
        vec![
            vec![0xE1], vec![0x17, 0xE1], vec![0xE1], vec![],
            vec![0xE0], vec![0x2C, 0xE0], vec![0xE0], vec![],
            vec![0xE3], vec![0x06, 0xE3], vec![0xE3], vec![],
            vec![0x17], vec![],
        ]
    );
    assert!(cleanup.pressed_keys.is_empty());
}

// ---------- fix13: lazy virtual keyboard attach / detach ----------

#[derive(Default)]
struct MockVirtualKeyboardHost {
    created: u32,
    removed: Vec<u64>,
    settled: u32,
    fail_remove: bool,
}

impl VirtualKeyboardHost for MockVirtualKeyboardHost {
    async fn create_keyboard(&mut self) -> Result<u64, PublicFailure> {
        self.created += 1;
        Ok(0x1000 + u64::from(self.created))
    }

    async fn remove_keyboard(&mut self, service_id: u64) -> Result<(), PublicFailure> {
        self.removed.push(service_id);
        if self.fail_remove {
            Err(PublicFailure::new(
                "keyboard_detach_failed",
                "keyboard_detach",
                true,
                "mock removal failure",
            ))
        } else {
            Ok(())
        }
    }

    async fn settle_after_attach(&mut self) {
        self.settled += 1;
    }
}

#[tokio::test]
async fn virtual_keyboard_is_not_attached_until_the_first_key_and_stays_attached_while_typing() {
    let mut keyboard = VirtualKeyboard::default();
    let mut host = MockVirtualKeyboardHost::default();
    assert!(!keyboard.is_attached(), "session start must not register a virtual keyboard");
    assert_eq!(host.created, 0);

    let first = keyboard.ensure_attached_with(&mut host).await.unwrap();
    assert!(keyboard.is_attached());
    assert_eq!(host.created, 1);
    assert_eq!(host.settled, 1, "a fresh keyboard waits for iOS to attach it");

    let second = keyboard.ensure_attached_with(&mut host).await.unwrap();
    assert_eq!(first, second, "later keys reuse the attached keyboard");
    assert_eq!(host.created, 1);
    assert_eq!(host.settled, 1, "no settle delay on later keys");
}

#[tokio::test]
async fn virtual_keyboard_detach_removes_it_once_and_is_idempotent() {
    let mut keyboard = VirtualKeyboard::default();
    let mut host = MockVirtualKeyboardHost::default();

    assert!(!keyboard.detach_with(&mut host).await.unwrap());
    assert!(host.removed.is_empty(), "detach while never attached touches nothing");

    let id = keyboard.ensure_attached_with(&mut host).await.unwrap();
    assert!(keyboard.detach_with(&mut host).await.unwrap());
    assert_eq!(host.removed, vec![id]);
    assert!(!keyboard.is_attached());

    assert!(!keyboard.detach_with(&mut host).await.unwrap());
    assert_eq!(host.removed, vec![id], "second detach is a no-op");
}

#[tokio::test]
async fn virtual_keyboard_reattaches_on_the_next_key_after_a_detach() {
    let mut keyboard = VirtualKeyboard::default();
    let mut host = MockVirtualKeyboardHost::default();
    let first = keyboard.ensure_attached_with(&mut host).await.unwrap();
    keyboard.detach_with(&mut host).await.unwrap();

    let again = keyboard.ensure_attached_with(&mut host).await.unwrap();
    assert!(keyboard.is_attached());
    assert_eq!(host.created, 2);
    assert_ne!(first, again, "re-attach registers a fresh keyboard surface");
    assert_eq!(host.settled, 2);
}

#[tokio::test]
async fn virtual_keyboard_failed_detach_still_forgets_the_old_keyboard() {
    let mut keyboard = VirtualKeyboard::default();
    let mut host = MockVirtualKeyboardHost {
        fail_remove: true,
        ..Default::default()
    };
    keyboard.ensure_attached_with(&mut host).await.unwrap();
    assert!(keyboard.detach_with(&mut host).await.is_err());
    assert!(!keyboard.is_attached());
    host.fail_remove = false;
    keyboard.ensure_attached_with(&mut host).await.unwrap();
    assert_eq!(host.created, 2);
    assert!(keyboard.is_attached());
}

#[test]
fn detach_keyboard_command_has_a_trace_label_without_input_content() {
    assert_eq!(
        input_trace_label(&ControlCommand::DetachKeyboard).as_deref(),
        Some("keyboard_detach")
    );
}

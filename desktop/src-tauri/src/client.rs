//! The League client the supervisor is attached to, shared with the commands
//! and watchers that read it on demand.

use std::sync::{Arc, RwLock};

use lcu::LcuClient;

/// The attached client, `None` whenever no client is — including a tape replay
/// or the simulator, which stand in for the client's events but not for its
/// API. The supervisor lends it for as long as a session lasts
/// (`supervisor::Lent`).
#[derive(Clone, Default)]
pub struct SharedClient(Arc<RwLock<Option<Arc<LcuClient>>>>);

impl SharedClient {
    /// The client attached right now, if one is.
    pub fn current(&self) -> Option<Arc<LcuClient>> {
        self.0.read().expect("client lock poisoned").clone()
    }

    /// The client attached right now, or the reason a command answers without one.
    pub fn attached(&self) -> Result<Arc<LcuClient>, String> {
        self.current()
            .ok_or_else(|| "the League client is not running".to_string())
    }

    pub(crate) fn set(&self, client: Option<Arc<LcuClient>>) {
        *self.0.write().expect("client lock poisoned") = client;
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use lcu::Credentials;

    #[test]
    fn lends_the_attached_client_to_every_clone_until_it_goes() {
        let shared = SharedClient::default();
        let reader = shared.clone();
        assert!(reader.current().is_none());
        assert_eq!(
            reader.attached().err().as_deref(),
            Some("the League client is not running")
        );

        let client = Arc::new(
            LcuClient::new(Credentials {
                port: 1,
                token: "token".into(),
            })
            .expect("a client"),
        );
        shared.set(Some(client.clone()));
        assert!(Arc::ptr_eq(&reader.attached().expect("attached"), &client));

        shared.set(None);
        assert!(reader.current().is_none());
    }
}

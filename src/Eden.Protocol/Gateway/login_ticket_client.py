"""Keep the game-login ticket on the native build 3662168 gateway connection."""


def install_gateway_login_ticket():
    import monolithconfig
    from publicGateway.publicGatewaySvc import PublicGatewaySvc

    if getattr(PublicGatewaySvc.setup_local_dev_token, '_eden_login_ticket', False):
        return

    def connect_with_login_ticket(self, _user_id):
        # The native service already reads /ssoToken on startup. Its session
        # callback replaces opaque tickets because only JWTs decode as user data.
        ticket = monolithconfig.get_user_jwt()
        if ticket:
            self.publicGateway.set_auth_token(ticket)
            self.publicGateway.connect()

    connect_with_login_ticket._eden_login_ticket = True
    PublicGatewaySvc.setup_local_dev_token = connect_with_login_ticket


install_gateway_login_ticket()

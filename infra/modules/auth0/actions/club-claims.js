// club-claims (post-login): the claims club-api reads (ClubClaims in
// services/club-api/src/ClubLibertador.Api/Infrastructure/Auth/CallerAccess.cs) and MFA for administrators.
// Plan, subscription and the admin role are never sent as claims: club-api reads them from `members` per request.
const NAMESPACE = 'https://clublibertador.com/';

exports.onExecutePostLogin = async (event, api) => {
  const user = event.user;
  const completedMfa = (event.authentication?.methods ?? []).some((method) => method.name === 'mfa');
  const isRefresh = event.transaction?.protocol === 'oauth2-refresh-token';
  const isAdmin = user.app_metadata?.admin === true;

  // MFA can't be challenged during a refresh-token exchange; an admin whose session lacks it gets
  // 403 mfa_required from club-api and signs in again, which challenges here.
  let mfa = completedMfa;
  if (isAdmin && !isRefresh) {
    api.multifactor.enable('any', { allowRememberBrowser: false });
    mfa = true; // the token is only issued after the challenge succeeds
  }

  api.accessToken.setCustomClaim(`${NAMESPACE}email`, user.email ?? null);
  api.accessToken.setCustomClaim(`${NAMESPACE}email_verified`, user.email_verified === true);
  api.accessToken.setCustomClaim(`${NAMESPACE}name`, user.name ?? user.nickname ?? null);
  api.accessToken.setCustomClaim(`${NAMESPACE}mfa`, mfa);
};

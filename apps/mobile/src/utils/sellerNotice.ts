import { SellerStatus, SellerStatusDto } from '@greenart/shared-types';

export function sellerNotice(data?: SellerStatusDto) {
  const application = data?.application;
  if (!application || application.status !== data.status) return null;
  const id = application.id + '-' + application.version;
  const feedback = application.applicantFeedback?.trim();
  switch (data.status) {
    case SellerStatus.Approved:
      return { id, title: 'Seller verification approved', message: feedback || 'You can now list your land in the Sell tab.' };
    case SellerStatus.Rejected:
      return { id, title: 'Seller application rejected', message: feedback ? 'Reason: ' + feedback : 'Contact support for the reason.' };
    case SellerStatus.NeedsInformation:
      return { id, title: 'Seller application needs corrections', message: feedback || 'Update your application in the Sell tab.' };
    default:
      return null;
  }
}

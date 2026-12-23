import { lazy, Suspense } from 'react';
import { BrowserRouter, Route, Routes } from 'react-router-dom';
import { RingTLoader } from '../components/RingTLoader';

// Loaded separately so someone opening a shared wishlist on their phone doesn't download the admin portal.
const AdminPortal = lazy(() => import('./AdminPortal').then((m) => ({ default: m.AdminPortal })));
const SharedWishlistPage = lazy(() =>
  import('../features/wishlist/SharedWishlistPage').then((m) => ({ default: m.SharedWishlistPage }))
);

export function App() {
  return (
    <BrowserRouter>
      <Suspense
        fallback={
          <div className="tf-auth-restoring">
            <RingTLoader size={64} variant="light" />
          </div>
        }
      >
        <Routes>
          <Route path="/w/:shareToken" element={<SharedWishlistPage />} />
          <Route path="*" element={<AdminPortal />} />
        </Routes>
      </Suspense>
    </BrowserRouter>
  );
}

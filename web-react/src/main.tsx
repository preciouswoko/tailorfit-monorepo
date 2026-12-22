import React from 'react';
import ReactDOM from 'react-dom/client';
import './styles/brand.css';
import './styles/portal.css';
import { App } from './app/App';

const savedTheme = localStorage.getItem('tf_admin_theme');
if (savedTheme === 'dark' || savedTheme === 'light') {
  document.documentElement.dataset.theme = savedTheme;
}

ReactDOM.createRoot(document.getElementById('root')!).render(
  <React.StrictMode>
    <App />
  </React.StrictMode>
);
